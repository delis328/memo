using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

partial class Memo : Sheet
{
    readonly Store store;
    readonly Label weekday;
    readonly Button[] tabs = new Button[3];
    readonly Label title, count, empty, box;
    readonly Button prev, next, today, search, submit, older, newer;
    readonly TextBox input = new TextBox();
    int dragFrom=-1,dragTo=-1;
    bool Sortable { get { return !searching && tab!=2; } }
    readonly ListBox list = new ListBox();
    readonly Font bold, crossed;
    readonly System.Windows.Forms.Timer midnight=new System.Windows.Forms.Timer();
    DateTime date = DateTime.Today, currentDay=DateTime.Today;
    int tab, page;
    string query = "", draft = "";
    bool searching;
    string Day { get { return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); } }
    const AnchorStyles RightTop = AnchorStyles.Right | AnchorStyles.Top;
    const AnchorStyles Wide = RightTop | AnchorStyles.Left;

    [STAThread] static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length>0 && args[0]=="--apply") { Installer.Apply(args); return; }
        Guid token;
        bool resume=args.Length==2 && Guid.TryParseExact(args[1],"N",out token);
        bool updated=resume && args[0]=="--updated";
        bool restored=resume && args[0]=="--restored";
        if(!updated && !restored && Installer.Installing()) return;
        bool first;
        using (var guard = new Mutex(true, @"Local\DailyMemo_B41A4", out first)) {
            if (!first) { Ui.Prompt(null,"日笺已打开","请点击任务栏、托盘或桌面上的日笺图标。"); return; }
            try {
                string dir=Installer.DataDir;
                Directory.CreateDirectory(dir);
                using (var db = new Store(Path.Combine(dir,"memo.db")))
                using (var window = new Memo(db,dir,Environment.GetFolderPath(Environment.SpecialFolder.Startup))) {
                    if(updated || restored) window.Shown+=delegate {
                        Installer.Ready(args[1],updated);
                        if(restored) Ui.Prompt(window,"更新未完成","已重新打开旧版本。请稍后重试，或手动下载新版。");
                    };
                    Application.Run(window);
                }
            } catch (Exception ex) { if(!updated) Ui.Prompt(null,"运行失败",ex.Message); }
        }
    }
    Label Caption(string text, int x, int y, int w, int h)
    {
        var l = new Label { Text=text, TextAlign=ContentAlignment.MiddleLeft, ForeColor=Ui.Muted, UseMnemonic=false };
        l.SetBounds(x,y,w,h); Controls.Add(l); return l;
    }
    Button Btn(string text, int x, int y, int w, Action click, bool right=false)
    {
        var b=Ui.ActionButton(text,x,y,w); b.Height=34;
        if (right) b.Anchor=RightTop;
        b.Click += delegate { click(); }; Controls.Add(b); return b;
    }
    public Memo(Store db,string dataDir,string startupDir)
    {
        store=db; Text="日笺"; StartPosition=FormStartPosition.CenterScreen;
        bold=new Font(Font,FontStyle.Bold); crossed=new Font(Font,FontStyle.Strikeout);
        ClientSize=new Size(464,616); MinimumSize=new Size(452,418);
        title=Caption("",22,16,272,42); title.Font=Ui.Heading; title.ForeColor=Ui.Ink;
        weekday=Caption("",160,21,80,36); weekday.BringToFront();
        prev=Btn("‹",292,20,32,delegate { Navigate(0,date.AddDays(-1)); },true);
        next=Btn("›",378,20,32,delegate { Navigate(0,date.AddDays(1)); },true);
        prev.Font=next.Font=new Font("Segoe UI",16);
        today=Btn("今天",324,20,54,delegate { Navigate(0,DateTime.Today); },true);
        search=Btn("",410,20,34,SearchMode,true); prev.AccessibleName="前一天"; next.AccessibleName="后一天";
        search.Paint += delegate(object sender, PaintEventArgs e) {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(Ui.Ink,2)) {
                if(searching) { e.Graphics.DrawLine(pen,11,11,23,23); e.Graphics.DrawLine(pen,23,11,11,23); }
                else { e.Graphics.DrawEllipse(pen,9,8,13,13); e.Graphics.DrawLine(pen,20,19,26,25); }
            }
        };
        string[] names={"任务清单","备忘","历史"};
        for(int i=0;i<3;i++) {
            int n=i; tabs[i]=Btn(names[i],22+i*80,70,76,delegate { Navigate(n, n==0 ? DateTime.Today : date); });
        }
        count=Caption("",272,70,168,34); count.Font=Ui.Small; count.Anchor=RightTop; count.TextAlign=ContentAlignment.MiddleRight;
        box=Caption("",22,122,328,44); box.Anchor=Wide;
        input.Name="entry"; input.BorderStyle=BorderStyle.None; input.ForeColor=Ui.Ink; input.MaxLength=500;
        input.SetBounds(16,12,296,24); input.Anchor=Wide; Ui.Field(box,input);
        input.KeyDown += delegate(object s,KeyEventArgs e) { if(e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; Submit(); } };
        submit=Ui.ActionButton("添加",358,122,84,true); submit.Anchor=RightTop; submit.Height=44;
        submit.Click+=delegate { Submit(); }; Controls.Add(submit);
        list.SetBounds(22,181,420,349); list.Anchor=Wide|AnchorStyles.Bottom; list.IntegralHeight=false;
        list.BorderStyle=BorderStyle.None; list.DrawMode=DrawMode.OwnerDrawVariable;
        list.MeasureItem+=delegate(object sender,MeasureItemEventArgs e) {
            e.ItemHeight=54+(e.Index>=0 && ((Entry)list.Items[e.Index]).Divider!=null ? 28:0);
        };
        list.DrawItem+=DrawRow; list.MouseClick+=RowClick;
        list.MouseDown+=delegate(object sender,MouseEventArgs e) {
            if(e.Button==MouseButtons.Left && OnGrip(e.Location)) {
                dragFrom=list.IndexFromPoint(e.Location); list.Capture=true;
            }
        };
        list.MouseMove+=delegate(object sender,MouseEventArgs e) {
            if(dragFrom<0) { list.Cursor=OnGrip(e.Location) ? Cursors.SizeNS:Cursors.Default; return; }
            if(!list.Capture) { EndDrag(); return; }
            if(e.Y<10 && list.TopIndex>0) list.TopIndex--;
            if(e.Y>list.ClientSize.Height-10 && list.TopIndex+1<list.Items.Count) list.TopIndex++;
            int target=DropTarget(e.Location);
            list.Cursor=target<0 ? Cursors.No:Cursors.SizeNS;
            if(target!=dragTo) { dragTo=target; list.Invalidate(); }
        };
        list.MouseUp+=delegate(object sender,MouseEventArgs e) {
            if(dragFrom<0) return;
            int from=dragFrom,to=DropTarget(e.Location);
            EndDrag();
            if(e.Button!=MouseButtons.Left || to<0 || to==from) return;
            try {
                var rows=new Entry[list.Items.Count]; list.Items.CopyTo(rows,0);
                store.Move(rows,from,to); LoadRows(list.TopIndex,to);
            } catch(Exception ex) { Error(ex); }
        };
        list.KeyDown+=delegate(object s,KeyEventArgs e) {
            if(e.KeyCode==Keys.Enter || e.KeyCode==Keys.Space || e.KeyCode==Keys.Delete) {
                e.SuppressKeyPress=true; OpenRow(list.SelectedIndex,e.KeyCode==Keys.Space,e.KeyCode==Keys.Delete);
            }
        };
        Controls.Add(list); empty=Caption("",22,223,420,68); empty.Anchor=Wide; empty.TextAlign=ContentAlignment.MiddleCenter; empty.BringToFront();
        newer=Btn("上一页",306,536,68,delegate { page--; LoadRows(); });
        older=Btn("下一页",374,536,68,delegate { page++; LoadRows(); });
        older.Anchor=newer.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
        InitWindow(dataDir,startupDir);
        midnight.Tick+=delegate { CheckDate(); };
        Activated+=delegate { CheckDate(); };
        Shown+=delegate { input.Focus(); }; LoadRows(); CheckDate();
    }
    void CheckDate()
    {
        var now=DateTime.Now;
        midnight.Interval=Math.Max(1,(int)(now.Date.AddDays(1)-now).TotalMilliseconds+100);
        midnight.Start();
        AdvanceDate(now.Date);
    }
    internal void AdvanceDate(DateTime day)
    {
        if(day==currentDay) return;
        if(tab==0 && date==currentDay) date=day;
        currentDay=day;
        if(tab==0 && !searching) LoadRows();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) { midnight.Dispose(); tray.Dispose(); if(badge!=null) badge.Dispose(); trayMenu.Dispose(); bold.Dispose(); crossed.Dispose(); }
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
        CheckDate();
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
    void Error(Exception ex) { Ui.Prompt(Form.ActiveForm ?? this,"操作失败",ex.Message); }
    void LoadRows(int top=0, int selected=-1)
    {
        bool tasks=!searching && tab==0, history=!searching && tab>=2;
        title.Text=searching ? "搜索记录" : tab==1 ? "全部备忘" : tab==2 ? "历史记录" : tab==3 ? Day : date.ToString(date.Year==DateTime.Today.Year ? "M月d日" : "yyyy年M月d日",CultureInfo.GetCultureInfo("zh-CN"));
        weekday.Visible=tasks;
        if(tasks) {
            weekday.Text=date.ToString("dddd",CultureInfo.GetCultureInfo("zh-CN"));
            title.Width=TextRenderer.MeasureText(title.Text,title.Font).Width;
            weekday.Left=title.Right+2;
        }
        else title.Width=272;
        today.Visible=next.Visible=prev.Visible=tasks; search.Invalidate();
        for(int i=0;i<3;i++) {
            bool active=!searching && i==Math.Min(tab,2);
            tabs[i].Font=active ? bold:Font; tabs[i].ForeColor=active ? Ui.Accent:Ui.Muted;
            tabs[i].BackColor=active ? Ui.Leaf:Color.White;
        }
        search.AccessibleName=searching ? "退出搜索":"搜索全部记录";
        box.Visible=!history;
        input.AccessibleName=searching ? "搜索任务和备忘" : tasks ? "输入一项任务" : "记下备忘内容";
        submit.Top=history ? tabs[0].Top:box.Top;
        submit.Height=history ? tabs[0].Height:box.Height;
        count.Visible=tasks;
        list.Top=history ? box.Top:box.Bottom+15;
        submit.Text=searching ? "搜索" : tab==1 ? "写备忘" : tab==2 ? "今天" : tab==3 ? "返回" : "添加";
        EndDrag();
        list.BeginUpdate(); list.Items.Clear(); count.Text=""; older.Visible=newer.Visible=false;
        try {
            var rows=store.Read(searching ? 4:tab,Day,query,page,currentDay.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            if(rows.Count==0 && page>0) { page--; rows=store.Read(searching ? 4:tab,Day,query,page); }
            bool more=rows.Count>Store.PageSize && (searching || tab==1 || tab==2);
            if(more) rows.RemoveAt(Store.PageSize);
            newer.Visible=page>0; older.Visible=more;
            list.Height=(page>0 || more ? newer.Top-6:ClientSize.Height-18)-list.Top;
            int done=0;
            string previous=Day;
            foreach(var row in rows) {
                if(tasks && row.Day!=previous) {
                    row.Divider=DividerText(row.Day,date);
                    previous=row.Day;
                }
                list.Items.Add(row); if(row.Done) done++;
            }
            if(rows.Count>0) { list.SelectedIndex=Math.Min(selected,rows.Count-1); list.TopIndex=Math.Min(top,rows.Count-1); }
            count.Text=tasks ? "已完成  "+done+" / "+rows.Count : "";
            empty.Text=searching ? "没有匹配的记录" : tasks ? "暂无任务" : tab==1 ? "暂无备忘" : "暂无记录";
            list.Visible=rows.Count>0; empty.Visible=rows.Count==0;
        } catch(Exception ex) { list.Visible=false; empty.Visible=true; empty.Text="读取失败"; Error(ex); }
        finally { list.EndUpdate(); }
    }
    internal static string DividerText(string day,DateTime today)
    {
        var source=DateTime.ParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        int age=(today-source).Days;
        return (age==1 ? "昨天" : age==2 ? "前天" : source.ToString("yyyy年M月d日",CultureInfo.InvariantCulture))+"遗留";
    }
    static readonly PointF[] Star={new PointF(15,16),new PointF(18,23),new PointF(26,24),new PointF(20,29),
        new PointF(22,37),new PointF(15,33),new PointF(8,37),new PointF(10,29),new PointF(4,24),new PointF(12,23)};
    void DrawRow(object sender,DrawItemEventArgs e)
    {
        if(e.Index<0) return;
        Entry row=(Entry)list.Items[e.Index]; var g=e.Graphics; var r=e.Bounds;
        if(row.Divider!=null) {
            g.FillRectangle(Brushes.White,r.X,r.Y,r.Width,28);
            TextRenderer.DrawText(g,row.Divider,Ui.Small,new Point(3,r.Top+5),Ui.Muted);
            int start=TextRenderer.MeasureText(row.Divider,Ui.Small).Width+12;
            using(var pen=new Pen(Color.FromArgb(217,228,221))) g.DrawLine(pen,start,r.Top+14,r.Right-6,r.Top+14);
            r.Y+=28; r.Height-=28;
        }
        using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0 ? Ui.Paper:Color.White)) g.FillRectangle(brush,r);

        bool group=row.Id=="", meta=searching || row.Note;
        int x=group ? 4 : 36;
        if(!group && !row.Note) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var check=new Rectangle(5,r.Top+17,19,19);
            if(row.Done) {
                using(var brush=new SolidBrush(Ui.Accent)) g.FillEllipse(brush,check);
                using(var pen=new Pen(Color.White,2)) g.DrawLines(pen,new[]{new Point(9,r.Top+26),new Point(13,r.Top+30),new Point(20,r.Top+22)});
            } else using(var border=new Pen(Color.FromArgb(137,163,152),1.5f)) g.DrawEllipse(border,check);
            g.SmoothingMode=SmoothingMode.None;
        } else if(row.Note) {
            var state=g.Save(); g.TranslateTransform(0,r.Top); g.SmoothingMode=SmoothingMode.AntiAlias;
            if(row.Starred) using(var fill=new SolidBrush(Color.FromArgb(239,174,49))) g.FillPolygon(fill,Star);
            using(var pen=new Pen(row.Starred ? Color.FromArgb(197,128,21):Ui.Muted,1.5f)) {
                pen.LineJoin=LineJoin.Round; g.DrawPolygon(pen,Star);
            }
            g.Restore(state);
        }
        if(Sortable) {
            using(var pen=new Pen(e.Index==dragFrom ? Ui.Accent:Color.FromArgb(143,160,153),1.5f)) {
                for(int y=23;y<=31;y+=4) g.DrawLine(pen,r.Right-24,r.Top+y,r.Right-10,r.Top+y);
            }
            if(e.Index==dragTo && dragTo!=dragFrom) {
                int y=dragTo>dragFrom ? r.Bottom-2:r.Top+1;
                using(var pen=new Pen(Ui.Accent,2)) g.DrawLine(pen,4,y,r.Right-5,y);
            }
            r.Width-=32;
        }
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g,group ? row.Day:row.Body.Replace("\r","").Replace('\n',' '),row.Done ? crossed:Font,new Rectangle(x,r.Top+(meta ? 4:0),r.Width-x-8,meta ? 25:54),row.Done ? Ui.Muted:Ui.Ink,flags);
        if(meta) TextRenderer.DrawText(g,row.Day+(row.Note ? "   备忘":"   任务"),Ui.Small,new Rectangle(x,r.Top+28,r.Width-x,21),Ui.Muted,flags);
        if(group) TextRenderer.DrawText(g,row.Body+"    ›",Font,new Rectangle(120,r.Top,r.Width-128,54),Ui.Muted,flags|TextFormatFlags.Right);
    }
    bool OnGrip(Point p)
    {
        int i=list.IndexFromPoint(p);
        return Sortable && i>=0 && p.X>=list.ClientSize.Width-34 && p.Y>=list.GetItemRectangle(i).Bottom-54;
    }
    int DropTarget(Point p)
    {
        int i=list.IndexFromPoint(p);
        if(i<0 || p.Y<list.GetItemRectangle(i).Bottom-54) return -1;
        var a=(Entry)list.Items[dragFrom]; var b=(Entry)list.Items[i];
        return a.Note==b.Note && (a.Note ? a.Starred==b.Starred:a.Day==b.Day) ? i:-1;
    }
    void EndDrag()
    {
        if(dragFrom<0) return;
        dragFrom=dragTo=-1; list.Capture=false; list.Cursor=Cursors.Default; list.Invalidate();
    }
    void RowClick(object sender,MouseEventArgs e)
    {
        int i=list.IndexFromPoint(e.Location);
        if(dragFrom>=0 || OnGrip(e.Location) || e.Button!=MouseButtons.Left || i<0 || e.Y<list.GetItemRectangle(i).Bottom-54) return;
        OpenRow(i,e.X<32,false);
    }
    void OpenRow(int i,bool toggle,bool delete)
    {
        if(i<0) return;
        Entry row=(Entry)list.Items[i]; int top=list.TopIndex;
        if(row.Id=="") { Navigate(3,DateTime.ParseExact(row.Day,"yyyy-MM-dd",CultureInfo.InvariantCulture)); return; }
        try {
            if(delete) { if(!Remove(row)) return; }
            else if(toggle) {
                store.Toggle(row);
                if(row.Note) { page=0; LoadRows(); return; }
            }
            else if(!Editor(row,row.Body)) return;
            LoadRows(top,i);
        } catch(Exception ex) { Error(ex); }
    }
    bool Remove(Entry row)
    {
        if(!Ui.Prompt(Form.ActiveForm ?? this,row.Note ? "删除这条备忘？":"删除这项任务？","删除后无法恢复。",true)) return false;
        store.Delete(row); return true;
    }
    bool Editor(Entry row,string value)
    {
        bool note=row==null || row.Note;
        string heading=note ? (row==null ? "新建备忘":"编辑备忘") : "编辑任务";
        using(var dialog=Ui.Dialog(heading,note ? 328:186)) {
            var dateLabel=new Label { Text=row==null ? DateTime.Today.ToString("yyyy-MM-dd"):row.Day,
                ForeColor=Ui.Muted, Font=Ui.Small, TextAlign=ContentAlignment.MiddleRight };
            dateLabel.SetBounds(240,18,160,28); dialog.Controls.Add(dateLabel);
            var panel=new Panel();
            panel.SetBounds(24,62,376,dialog.ClientSize.Height-142); dialog.Controls.Add(panel);
            var text=new TextBox { Multiline=note,AcceptsReturn=note,ScrollBars=note ? ScrollBars.Vertical:ScrollBars.None,
                Text=value,MaxLength=note ? 32000:500,BorderStyle=BorderStyle.None,ForeColor=Ui.Ink,AccessibleName=heading };
            text.SetBounds(12,12,352,panel.Height-24); Ui.Field(panel,text);
            var save=Ui.ActionButton("保存",316,dialog.ClientSize.Height-58,84,true);
            var cancel=Ui.ActionButton("取消",224,save.Top,84); cancel.DialogResult=DialogResult.Cancel;
            var remove=Ui.ActionButton("删除",12,save.Top,58); remove.ForeColor=Ui.Danger; remove.Visible=row!=null;
            dialog.Controls.AddRange(new Control[]{save,cancel,remove}); dialog.CancelButton=cancel; dialog.AcceptButton=save;
            text.Select(text.TextLength,0);
            dialog.Shown+=delegate { text.Focus(); text.Select(text.TextLength,0); };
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
