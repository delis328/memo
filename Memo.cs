using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

class Memo : Form
{
    readonly Store store;
    readonly Color ink = Color.FromArgb(33,48,47), muted = Color.FromArgb(96,112,109), green = Color.FromArgb(12,112,91);
    readonly Color paper = Color.FromArgb(244,246,242);
    readonly Button[] tabs = new Button[3];
    readonly Label title, count, empty, hint, box;
    readonly Button prev, next, today, search, submit, older, newer;
    readonly TextBox input = new TextBox();
    readonly ListBox list = new ListBox();
    readonly ToolTip tips = new ToolTip();
    readonly Font bold, crossed;
    DateTime date = DateTime.Today;
    int tab, page;
    string query = "", draft = "";
    bool searching;
    string Day { get { return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); } }
    const AnchorStyles RightTop = AnchorStyles.Right | AnchorStyles.Top;
    const AnchorStyles Wide = RightTop | AnchorStyles.Left;

    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var guard = new Mutex(true, @"Local\DailyMemo_B41A4", out first)) {
            if (!first) { MessageBox.Show("日笺已打开，请从任务栏切换。", "日笺"); return; }
            try {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DailyMemo");
                Directory.CreateDirectory(dir);
                using (var db = new Store(Path.Combine(dir,"memo.db")))
                using (var window = new Memo(db)) Application.Run(window);
            } catch (Exception ex) { MessageBox.Show(ex.Message, "日笺 · 运行失败"); }
        }
    }
    Label Caption(string text, int x, int y, int w, int h)
    {
        var l = new Label { Text=text, TextAlign=ContentAlignment.MiddleLeft, ForeColor=muted, UseMnemonic=false };
        l.SetBounds(x,y,w,h); Controls.Add(l); return l;
    }
    Button Btn(string text, int x, int y, int w, Action click, bool right=false)
    {
        var b = new Button { Text=text, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand, TabStop=true };
        b.FlatAppearance.BorderSize=0; b.FlatAppearance.MouseOverBackColor=Color.FromArgb(226,237,231);
        b.SetBounds(x,y,w,34); if (right) b.Anchor=RightTop;
        b.Click += delegate { click(); }; Controls.Add(b); return b;
    }
    public Memo(Store db)
    {
        store=db; Text="日笺"; ShowIcon=false; StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Microsoft YaHei UI",10); bold=new Font(Font,FontStyle.Bold); crossed=new Font(Font,FontStyle.Strikeout);
        ForeColor=ink; BackColor=Color.White; ClientSize=new Size(464,582); MinimumSize=new Size(468,430);
        title=Caption("",22,16,272,42); title.Font=new Font(Font.FontFamily,17,FontStyle.Bold); title.ForeColor=ink;
        prev=Btn("‹",292,20,32,delegate { Navigate(0,date.AddDays(-1)); },true);
        next=Btn("›",378,20,32,delegate { Navigate(0,date.AddDays(1)); },true);
        prev.Font=next.Font=new Font("Segoe UI",16);
        today=Btn("今天",324,20,54,delegate { Navigate(0,DateTime.Today); },true);
        search=Btn("",410,20,34,SearchMode,true); search.AccessibleName="搜索全部记录";
        tips.SetToolTip(search,"搜索全部记录  Ctrl+F"); tips.SetToolTip(prev,"前一天"); tips.SetToolTip(next,"后一天");
        search.Paint += delegate(object sender, PaintEventArgs e) {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(ink,2)) {
                if(searching) { e.Graphics.DrawLine(pen,11,11,23,23); e.Graphics.DrawLine(pen,23,11,11,23); }
                else { e.Graphics.DrawEllipse(pen,9,8,13,13); e.Graphics.DrawLine(pen,20,19,26,25); }
            }
        };
        string[] names={"任务清单","备忘","历史"};
        for(int i=0;i<3;i++) {
            int n=i; tabs[i]=Btn(names[i],16+i*84,72,84,delegate { Navigate(n, n==0 ? DateTime.Today : date); });
        }
        count=Caption("",272,72,168,34); count.Anchor=RightTop; count.TextAlign=ContentAlignment.MiddleRight;
        box=Caption("",22,122,336,44); box.BackColor=paper; box.Anchor=Wide;
        input.Name="entry"; input.BorderStyle=BorderStyle.None; input.BackColor=paper; input.ForeColor=ink; input.MaxLength=500;
        input.SetBounds(34,134,314,24); input.Anchor=Wide; Controls.Add(input); input.BringToFront();
        input.KeyDown += delegate(object s,KeyEventArgs e) { if(e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; Submit(); } };
        submit=Btn("添加",358,122,84,Submit,true); submit.Height=44; submit.BackColor=green; submit.ForeColor=Color.White;
        submit.FlatAppearance.MouseOverBackColor=Color.FromArgb(9,90,75); submit.BringToFront();
        list.SetBounds(22,181,420,349); list.Anchor=Wide|AnchorStyles.Bottom; list.IntegralHeight=false;
        list.BorderStyle=BorderStyle.None; list.DrawMode=DrawMode.OwnerDrawFixed; list.ItemHeight=54;
        list.DrawItem+=DrawRow; list.MouseClick+=RowClick;
        list.KeyDown+=delegate(object s,KeyEventArgs e) {
            if(e.KeyCode==Keys.Enter || e.KeyCode==Keys.Space || e.KeyCode==Keys.Delete) {
                e.SuppressKeyPress=true; OpenRow(list.SelectedIndex,e.KeyCode==Keys.Space,e.KeyCode==Keys.Delete);
            }
        };
        Controls.Add(list); empty=Caption("",22,223,420,68); empty.Anchor=Wide; empty.TextAlign=ContentAlignment.MiddleCenter; empty.BringToFront();
        hint=Caption("",22,538,284,32); hint.Anchor=AnchorStyles.Bottom|AnchorStyles.Left; hint.Font=new Font(Font.FontFamily,9);
        newer=Btn("上一页",306,536,68,delegate { page--; LoadRows(); });
        older=Btn("下一页",374,536,68,delegate { page++; LoadRows(); });
        older.Anchor=newer.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
        Shown+=delegate { input.Focus(); }; LoadRows();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) { tips.Dispose(); bold.Dispose(); crossed.Dispose(); }
        base.Dispose(disposing);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key)
    {
        if(key==(Keys.Control|Keys.F)) { if(!searching) SearchMode(); input.Focus(); input.SelectAll(); return true; }
        if(key==Keys.Escape && searching) { SearchMode(); return true; }
        return base.ProcessCmdKey(ref msg,key);
    }
    void Navigate(int target,DateTime d)
    {
        if(searching) { searching=false; input.Text=draft; }
        tab=target; date=d; page=0; query=""; LoadRows(); if(input.Visible) input.Focus();
    }
    void SearchMode()
    {
        if(searching) { Navigate(tab,date); return; }
        draft=input.Text; input.Clear(); searching=true; page=0; LoadRows(); input.Focus();
    }
    void Submit()
    {
        if(!searching && tab>=2) { Navigate(tab==2 ? 0:2,DateTime.Today); return; }
        string value=input.Text.Trim();
        if(searching) { query=value; page=0; }
        else if(tab==1) {
            if(!Editor(null,value)) return;
            input.Clear(); page=0;
        } else {
            if(value.Length==0) { input.Focus(); return; }
            try { store.Add(Day,false,value); } catch(Exception ex) { Error(ex); return; }
            input.Clear();
        }
        LoadRows(); input.Focus();
    }
    void Error(Exception ex) { MessageBox.Show(this,ex.Message,"日笺 · 操作失败",MessageBoxButtons.OK,MessageBoxIcon.Error); }
    void LoadRows(int top=0, int selected=-1)
    {
        bool tasks=!searching && tab==0, history=!searching && tab>=2;
        title.Text=searching ? "搜索记录" : tab==1 ? "全部备忘" : tab==2 ? "历史记录" : date.ToString(date.Year==DateTime.Today.Year ? "M月d日  dddd" : "yyyy年M月d日",CultureInfo.GetCultureInfo("zh-CN"));
        today.Visible=next.Visible=prev.Visible=tasks; search.Invalidate();
        tips.SetToolTip(search,searching ? "退出搜索  Esc" : "搜索全部记录  Ctrl+F");
        for(int i=0;i<3;i++) {
            bool active=!searching && i==Math.Min(tab,2);
            tabs[i].Font=active ? bold:Font; tabs[i].ForeColor=active ? green:muted; tabs[i].BackColor=active ? paper:Color.White;
        }
        box.Text=history ? (tab==2 ? "    选择日期，查看任务与备忘" : "    "+Day+" 的记录") : "";
        input.Visible=!history; submit.Text=searching ? "搜索" : tab==1 ? "写备忘" : tab==2 ? "今天" : tab==3 ? "返回" : "添加";
        hint.Text=history ? (tab==2 ? "点击日期查看当天记录" : "点击内容编辑，方框勾选完成") : searching ? "搜索所有日期的任务和备忘" : tasks ? "回车添加，点击内容编辑" : "点击“写备忘”可输入多行内容";
        list.BeginUpdate(); list.Items.Clear(); count.Text=""; older.Visible=newer.Visible=false;
        try {
            var rows=store.Read(searching ? 4:tab,Day,query,page);
            if(rows.Count==0 && page>0) { page--; rows=store.Read(searching ? 4:tab,Day,query,page); }
            bool more=rows.Count>Store.PageSize && (searching || tab==1 || tab==2);
            if(more) rows.RemoveAt(Store.PageSize);
            newer.Visible=page>0; older.Visible=more;
            int done=0;
            foreach(var row in rows) { list.Items.Add(row); if(row.Done) done++; }
            if(rows.Count>0) { list.SelectedIndex=Math.Min(selected,rows.Count-1); list.TopIndex=Math.Min(top,rows.Count-1); }
            count.Text=tasks ? "已完成  "+done+" / "+rows.Count : searching ? (query=="" ? "全部记录" : "搜索结果") : tab==3 ? Day : tab==1 ? "跨日期保存" : "按日期汇总";
            empty.Text=searching ? "没有匹配的记录" : tasks ? "这一天还没有任务\n在上方输入任务，按回车添加" : tab==1 ? "还没有备忘\n写下需要记住的事" : "暂无记录";
            empty.Visible=rows.Count==0;
        } catch(Exception ex) { empty.Visible=true; empty.Text="读取失败"; Error(ex); }
        finally { list.EndUpdate(); }
    }
    void DrawRow(object sender,DrawItemEventArgs e)
    {
        if(e.Index<0) return;
        Entry row=(Entry)list.Items[e.Index]; var g=e.Graphics; var r=e.Bounds;
        g.FillRectangle((e.State&DrawItemState.Selected)!=0 ? Brushes.WhiteSmoke:Brushes.White,r);
        g.DrawLine(Pens.WhiteSmoke,0,r.Bottom-1,r.Width,r.Bottom-1);
        bool group=row.Id=="", meta=searching || row.Note;
        int x=group ? 4 : 36;
        if(!group && !row.Note) {
            var check=new Rectangle(6,r.Top+18,17,17);
            if(row.Done) {
                using(var brush=new SolidBrush(green)) g.FillRectangle(brush,check);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(Color.White,2)) g.DrawLines(pen,new[]{new Point(9,r.Top+26),new Point(13,r.Top+30),new Point(20,r.Top+22)});
                g.SmoothingMode=SmoothingMode.None;
            } else g.DrawRectangle(Pens.DarkGray,check);
        } else if(row.Note) {
            using(var p=new Pen(green,1.5f)) { g.DrawRectangle(p,7,r.Top+17,15,19); g.DrawLine(p,10,r.Top+23,19,r.Top+23); g.DrawLine(p,10,r.Top+28,17,r.Top+28); }
        }
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g,group ? row.Day:row.Body.Replace("\r","").Replace('\n',' '),row.Done ? crossed:Font,new Rectangle(x,r.Top+(meta ? 4:0),r.Width-x-8,meta ? 25:54),row.Done ? muted:ink,flags);
        if(meta) TextRenderer.DrawText(g,row.Day+(row.Note ? "   备忘":"   任务"),hint.Font,new Rectangle(x,r.Top+28,r.Width-x,21),muted,flags);
        if(group) TextRenderer.DrawText(g,row.Body+"    ›",Font,new Rectangle(120,r.Top,r.Width-128,54),muted,flags|TextFormatFlags.Right);
    }
    void RowClick(object sender,MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left) OpenRow(list.IndexFromPoint(e.Location),e.X<32,false);
    }
    void OpenRow(int i,bool toggle,bool delete)
    {
        if(i<0) return;
        Entry row=(Entry)list.Items[i]; int top=list.TopIndex;
        if(row.Id=="") { Navigate(3,DateTime.ParseExact(row.Day,"yyyy-MM-dd",CultureInfo.InvariantCulture)); return; }
        try {
            if(delete) { if(!Remove(row)) return; }
            else if(toggle && !row.Note) store.Toggle(row);
            else if(!Editor(row,row.Body)) return;
            LoadRows(top,i);
        } catch(Exception ex) { Error(ex); }
    }
    bool Remove(Entry row)
    {
        if(MessageBox.Show(this,"删除这条记录？删除后无法恢复。","日笺",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return false;
        store.Delete(row); return true;
    }
    bool Editor(Entry row,string value)
    {
        bool note=row==null || row.Note;
        using(var dialog=new Form { Text=row==null ? "新建备忘" : "编辑记录  ·  "+row.Day, ClientSize=new Size(410,note ? 292:114),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=Color.White }) {
            var text=new TextBox { Multiline=note,AcceptsReturn=note,ScrollBars=note ? ScrollBars.Vertical:ScrollBars.None,Text=value,MaxLength=note ? 32000:500 };
            text.SetBounds(16,16,378,dialog.ClientSize.Height-84);
            var save=new Button { Text="保存",Width=84,Height=34,Left=310,Top=dialog.ClientSize.Height-50 };
            var cancel=new Button { Text="取消",Width=84,Height=34,Left=218,Top=save.Top,DialogResult=DialogResult.Cancel };
            var remove=new Button { Text="删除",Width=70,Height=34,Left=16,Top=save.Top,Visible=row!=null };
            dialog.Controls.AddRange(new Control[]{text,save,cancel,remove}); dialog.CancelButton=cancel; dialog.AcceptButton=save;
            dialog.Shown+=delegate { text.Select(text.TextLength,0); };
            remove.Click+=delegate { try { if(Remove(row)) dialog.DialogResult=DialogResult.OK; } catch(Exception ex) { Error(ex); } };
            save.Click+=delegate {
                string body=text.Text.Trim(); if(body=="") { text.Focus(); return; }
                try {
                    if(row==null) store.Add(DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),true,body);
                    else store.Edit(row,body);
                    dialog.DialogResult=DialogResult.OK;
                } catch(Exception ex) { Error(ex); }
            };
            return dialog.ShowDialog(this)==DialogResult.OK;
        }
    }
}
