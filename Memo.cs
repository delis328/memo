using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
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
    readonly DateWheel year=new DateWheel("year","年",262,70), month=new DateWheel("month","月",336,51), dayWheel=new DateWheel("day","日",391,51);
    System.Collections.Generic.List<DateTime> historyDays;
    readonly System.Windows.Forms.Timer hold=new System.Windows.Forms.Timer { Interval=350 };
    readonly System.Windows.Forms.Timer historyDelay=new System.Windows.Forms.Timer { Interval=90 };
    CancellationTokenSource pendingSearch;
    bool resizing;
    int completed;
    int pressed=-1,dragFrom=-1,dragTo=-1;
    bool Sortable { get { return !searching && tab!=2; } }
    readonly RowList list = new RowList();
    sealed class RowList : ListBox
    {
        internal int HotRow=-1;
        internal Action Scrolled;
        internal RowList()
        {
            SetStyle(ControlStyles.UserPaint,true);
            DoubleBuffered=true;
        }
        int wheelDelta;
        protected override CreateParams CreateParams
        {
            get {
                var cp=base.CreateParams;
                cp.Style&=~0x200000; // WS_VSCROLL: keep the native list, not its scrollbar.
                return cp;
            }
        }
        internal void ScrollWheel(int delta)
        {
            if(Items.Count==0) return;
            int move=WheelLines(ref wheelDelta,delta,Math.Max(1,ClientSize.Height/54));
            if(move==0) return;
            int before=TopIndex;
            int target=Math.Max(0,Math.Min(Items.Count-1,before-move));
            if(target==before) return;
            if(target>before && Items.Count-before<=ClientSize.Height/54 &&
                GetItemRectangle(Items.Count-1).Bottom<=ClientSize.Height) return;
            TopIndex=target;
            if(TopIndex==before) return;
            Scrolled();
            var p=PointToClient(MousePosition);
            Highlight(ClientRectangle.Contains(p) ? RowAt(p):-1);
        }
        internal Action MeasureViewport;
        internal void Highlight(int index)
        {
            if(index==HotRow) return;
            if((HotRow<0 || index<0) && SelectedIndex>=0 && SelectedIndex!=HotRow && SelectedIndex!=index)
                Invalidate(GetItemRectangle(SelectedIndex));
            if(HotRow>=0) Invalidate(GetItemRectangle(HotRow));
            HotRow=index;
            if(index>=0) Invalidate(GetItemRectangle(index));
        }
        internal int RowAt(Point p)
        {
            int i=IndexFromPoint(p);
            if(i<0) return -1;
            var bounds=GetItemRectangle(i);
            return bounds.Contains(p) && p.Y>=bounds.Top+(((Entry)Items[i]).Divider==null ? 0:28) ? i:-1;
        }
        // Native ListBox painting bypasses WinForms double buffering. Reuse the row renderer
        // on the buffered surface, including the background below the last item.
        protected override void OnPaint(PaintEventArgs e)
        {
            int selected=SelectedIndex;
            for(int i=TopIndex;i>=0 && i<Items.Count;i++) {
                var bounds=GetItemRectangle(i);
                if(bounds.Top>=e.ClipRectangle.Bottom) break;
                if(bounds.IntersectsWith(e.ClipRectangle))
                    OnDrawItem(new DrawItemEventArgs(e.Graphics,Font,bounds,i,i==selected ? DrawItemState.Selected:DrawItemState.None));
            }
        }
        protected override void WndProc(ref Message m)
        {
            // The native list selects the nearest item even below the last row.
            if((m.Msg==0x201 || m.Msg==0x203) && RowAt(new Point(unchecked((int)m.LParam.ToInt64())))<0) return;
            if(m.Msg==0x0f && MeasureViewport!=null) MeasureViewport(); // WM_PAINT
            if(m.Msg==0x20a) { // WM_MOUSEWHEEL
                ScrollWheel(unchecked((short)(m.WParam.ToInt64()>>16)));
                return;
            }
            bool setTop=m.Msg==0x197; // LB_SETTOPINDEX
            bool scroll=setTop || m.Msg==0x115 || m.Msg==0x100; // WM_VSCROLL, WM_KEYDOWN
            int before=scroll ? TopIndex:0;
            base.WndProc(ref m);
            if(scroll && TopIndex!=before && Items.Count>0) {
                if(setTop) Invalidate(); // A programmatic move may not schedule a paint.
                else Scrolled();
            }
        }
    }
    static int WheelLines(ref int wheelDelta,int delta,int page)
    {
        int lines=SystemInformation.MouseWheelScrollLines;
        if(lines<0) lines=page;
        wheelDelta+=delta*lines;
        int move=wheelDelta/SystemInformation.MouseWheelScrollDelta;
        wheelDelta%=SystemInformation.MouseWheelScrollDelta;
        return move;
    }
    sealed class ScrollThumb : Panel
    {
        readonly System.Windows.Forms.Timer hideThumb=new System.Windows.Forms.Timer { Interval=850 };
        readonly Control view;
        internal ScrollThumb(Control view,Action<int> wheel,Action<double> seek,Action refresh)
        {
            this.view=view;
            Name="scrollThumb"; Visible=false; Width=14;
            view.Parent.Controls.Add(this);
            view.SizeChanged+=delegate { Hide(); };
            Disposed+=delegate { hideThumb.Dispose(); };
            hideThumb.Tick+=delegate { hideThumb.Stop(); Hide(); };
            Paint+=delegate(object sender,PaintEventArgs e) {
                var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(Capture ? Ui.Accent:Color.FromArgb(131,167,154),4)) {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    g.DrawLine(pen,7,3,7,Height-3);
                }
            };
            MouseWheel+=delegate(object sender,MouseEventArgs e) { wheel(e.Delta); };
            int grab=-1;
            MouseDown+=delegate(object sender,MouseEventArgs e) {
                if(e.Button!=MouseButtons.Left) return;
                grab=e.Y; Capture=true; hideThumb.Stop(); Invalidate();
            };
            MouseMove+=delegate(object sender,MouseEventArgs e) {
                if(!Capture || grab<0) return;
                int travel=view.Height-Height;
                if(travel<=0) return;
                int y=Math.Max(0,Math.Min(travel,Top-view.Top+e.Y-grab));
                seek((double)y/travel);
                Top=view.Top+y;
            };
            MouseUp+=delegate { Capture=false; };
            MouseCaptureChanged+=delegate {
                if(Capture) return;
                grab=-1;
                if(Visible) refresh();
            };
        }
        internal void Position(int top,int last,int count)
        {
            hideThumb.Stop();
            if(last<=0 || !view.Visible) { Hide(); return; }
            int height=Math.Max(28,(int)((double)view.Height*(count-last)/count));
            int offset=(int)Math.Round((double)(view.Height-height)*Math.Min(last,top)/last);
            SetBounds(view.Right+1,view.Top+offset,Width,height);
            Show(); Invalidate();
            if(!Capture) hideThumb.Start();
        }
    }
    readonly ScrollThumb thumb;
    // Only a drag to the end needs exact heights for the as-yet unseen last viewport.
    int LastTop(bool exact=false)
    {
        int i=list.Items.Count,remaining=list.Height;
        while(i>0) {
            remaining-=exact ? MeasureRow(i-1):list.GetItemHeight(i-1);
            if(remaining<0) break;
            i--;
        }
        return Math.Min(i,list.Items.Count-1);
    }
    void ShowThumb() { thumb.Position(list.TopIndex,LastTop(),list.Items.Count); }
    readonly Font bold, crossed;
    readonly System.Windows.Forms.Timer midnight=new System.Windows.Forms.Timer();
    DateTime date = DateTime.Today, currentDay=DateTime.Today;
    int tab, page;
    string query = "", expandedDay;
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
    void DrawDateArrow(object sender,PaintEventArgs e)
    {
        var button=(Button)sender;
        int direction=button==prev ? -1:1;
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(button.Enabled ? Ui.Ink:Color.FromArgb(185,199,194),1.6f))
            e.Graphics.DrawLines(pen,new[]{new Point(16-2*direction,12),new Point(16+3*direction,17),new Point(16-2*direction,22)});
    }
    public Memo(Store db,string dataDir,string startupDir)
    {
        store=db; Text="日笺"; StartPosition=FormStartPosition.CenterScreen;
        bold=new Font(Font,FontStyle.Bold); crossed=new Font(Font,FontStyle.Strikeout);
        ClientSize=new Size(464,616); MinimumSize=new Size(452,418);
        title=Caption("",22,16,272,42); title.Font=Ui.Heading; title.ForeColor=Ui.Ink;
        weekday=Caption("",160,21,80,36); weekday.BringToFront();
        prev=Btn("",292,20,32,delegate { Navigate(0,date.AddDays(-1)); },true);
        next=Btn("",378,20,32,delegate { Navigate(0,date.AddDays(1)); },true);
        prev.Name="prev"; next.Name="next";
        prev.Paint+=DrawDateArrow; next.Paint+=DrawDateArrow;
        today=Btn("今天",324,20,54,delegate { Navigate(0,DateTime.Today); },true);
        search=Btn("",410,20,34,SearchMode,true); prev.AccessibleName="前一天"; next.AccessibleName="后一天";
        search.Name="search";
        search.Paint += delegate(object sender, PaintEventArgs e) {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(Ui.Ink,2)) {
                if(searching) { e.Graphics.DrawLine(pen,11,11,23,23); e.Graphics.DrawLine(pen,23,11,11,23); }
                else { e.Graphics.DrawEllipse(pen,9,8,13,13); e.Graphics.DrawLine(pen,20,19,26,25); }
            }
        };
        string[] names={"任务清单","备忘","历史"};
        for(int i=0;i<3;i++) {
            int n=i; tabs[i]=Btn(names[i],22+i*78,70,76,delegate { Navigate(n,date); });
        }
        count=Caption("",256,70,90,34); count.Name="progress"; count.Font=Ui.Small; count.Anchor=RightTop; count.TextAlign=ContentAlignment.MiddleRight;
        count.LocationChanged+=delegate {
            int slot=(count.Left-tabs[0].Left)/tabs.Length;
            for(int i=0;i<tabs.Length;i++) tabs[i].SetBounds(tabs[0].Left+i*slot,tabs[0].Top,slot-2,tabs[0].Height);
        };
        Controls.AddRange(new Control[]{year,month,dayWheel});
        year.Changed=month.Changed=dayWheel.Changed=LocateHistory;
        box=Caption("",22,tabs[0].Top,328,44); box.Anchor=Wide;
        input.Name="entry"; input.AccessibleName="搜索任务和备忘"; input.BorderStyle=BorderStyle.None; input.ForeColor=Ui.Ink; input.MaxLength=500;
        input.ImeMode=ImeMode.NoControl; // Do not inherit ImeMode.Disable from the surrounding Label.
        input.SetBounds(16,12,296,24); input.Anchor=Wide; Ui.Field(box,input);
        input.TextChanged+=delegate {
            if(searching && query.Length>0 && (String.IsNullOrWhiteSpace(input.Text) || (pendingSearch!=null && input.Text.Trim()!=query))) {
                query=""; page=0; LoadRows();
            }
        };
        input.KeyDown += delegate(object s,KeyEventArgs e) { if(e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; Submit(); } };
        submit=Ui.ActionButton("添加任务",358,70,84,true); submit.Anchor=RightTop;
        submit.Click+=delegate { Submit(); }; Controls.Add(submit);
        list.SetBounds(22,181,420,349); list.Anchor=Wide|AnchorStyles.Bottom; list.IntegralHeight=false;
        list.BorderStyle=BorderStyle.None; list.DrawMode=DrawMode.OwnerDrawVariable;
        // Offscreen rows start at the minimum height. Measure only the viewport before painting.
        list.MeasureItem+=delegate(object sender,MeasureItemEventArgs e) {
            e.ItemHeight=54+(e.Index>=0 && ((Entry)list.Items[e.Index]).Divider!=null ? 28:0);
        };
        ResizeBegin+=delegate { resizing=true; };
        ResizeEnd+=delegate { resizing=false; list.Invalidate(); };
        list.Resize+=delegate { list.Invalidate(); };
        list.MeasureViewport=MeasureVisible;
        list.DrawItem+=DrawRow; list.MouseClick+=RowClick;
        list.MouseLeave+=delegate { list.Highlight(-1); };
        Entry rightPressed=null;
        list.MouseDown+=delegate(object sender,MouseEventArgs e) {
            rightPressed=null;
            if(e.Button==MouseButtons.Right && dragFrom<0 && !hold.Enabled) {
                int i=list.RowAt(e.Location);
                if(i>=0) rightPressed=(Entry)list.Items[i];
            }
            if(e.Button!=MouseButtons.Left) return;
            pressed=list.RowAt(e.Location);
            if(Sortable && pressed>=0) hold.Start();
        };
        hold.Tick+=delegate {
            hold.Stop();
            if(pressed<0 || !list.Capture) return;
            dragFrom=pressed; list.Highlight(dragFrom); list.Cursor=Cursors.SizeNS;
        };
        list.MouseCaptureChanged+=delegate {
            if(list.Capture) return;
            hold.Stop();
            // Normal release also loses capture just before MouseUp commits the move.
            if(dragFrom>=0) list.BeginInvoke(new Action(delegate { if(!list.Capture) EndDrag(); }));
        };
        list.MouseMove+=delegate(object sender,MouseEventArgs e) {
            if(dragFrom<0) {
                int row=list.RowAt(e.Location);
                if(pressed>=0 && row!=pressed) { hold.Stop(); pressed=-1; }
                list.Highlight(row);
                return;
            }
            if(!list.Capture) { EndDrag(); return; }
            int top=list.TopIndex;
            if(e.Y<10 && list.TopIndex>0) list.TopIndex--;
            if(e.Y>list.ClientSize.Height-10 && list.TopIndex+1<list.Items.Count) list.TopIndex++;
            if(top!=list.TopIndex) ShowThumb();
            int target=DropTarget(e.Location);
            list.Cursor=target<0 ? Cursors.No:Cursors.SizeNS;
            if(target!=dragTo) { dragTo=target; list.Invalidate(); }
        };
        list.MouseUp+=delegate(object sender,MouseEventArgs e) {
            if(e.Button==MouseButtons.Right && rightPressed!=null) {
                int i=list.RowAt(e.Location);
                if(i>=0 && list.Items[i]==rightPressed && rightPressed.Id!="") OpenRow(i,true,false);
                rightPressed=null;
            }
            if(e.Button!=MouseButtons.Left) return;
            int from=dragFrom,to=from<0 ? -1:DropTarget(e.Location);
            EndDrag();
            if(to<0 || to==from) return;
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
        thumb=new ScrollThumb(list,list.ScrollWheel,fraction=>list.TopIndex=(int)Math.Round(fraction*LastTop(fraction==1)),ShowThumb);
        list.Scrolled=ShowThumb;
        InitWindow(dataDir,startupDir);
        historyDelay.Tick+=delegate {
            historyDelay.Stop();
            var selected=new DateTime(year.Value,month.Value,dayWheel.Value);
            page=historyDays.IndexOf(selected)/Store.PageSize;
            expandedDay=selected.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            LoadRows(0,-1,expandedDay);
        };
        midnight.Tick+=delegate { CheckDate(); };
        Activated+=delegate { CheckDate(); };
        LoadRows(); CheckDate();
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
        if(date==currentDay || date>day) date=day;
        currentDay=day;
        if(searching) return;
        if(tab==0) LoadRows(); else UpdateHeading();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) {
            CancelSearch(); historyDelay.Dispose(); hold.Dispose(); midnight.Dispose();
            tray.Dispose(); if(badge!=null) badge.Dispose(); trayMenu.Dispose(); bold.Dispose(); crossed.Dispose();
        }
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
        if(searching) { searching=false; input.Clear(); }
        expandedDay=null; tab=target; date=target==0 && d>currentDay ? currentDay:d; page=0; query=""; LoadRows();
    }
    void SearchMode()
    {
        if(searching) { Navigate(tab,date); return; }
        searching=true; page=0; LoadRows(); input.Focus();
    }
    void Submit()
    {
        CheckDate();
        if(!searching && tab==2) return;
        if(searching) query=input.Text.Trim();
        else if(!Editor(null)) return;
        page=0; LoadRows();
        if(searching) input.Focus();
    }
    sealed class DateWheel : Control
    {
        const int Step=22;
        int[] options;
        int index,delta,anchor;
        bool moved;
        internal Action<DateWheel> Changed;
        internal int Value { get { return options[index]; } }
        internal DateWheel(string name,string unit,int left,int width)
        {
            Name=name; AccessibleName=unit; AccessibleRole=AccessibleRole.SpinButton;
            DoubleBuffered=true; Cursor=Cursors.Hand;
            SetBounds(left,70,width,34); Anchor=RightTop; Visible=false;
        }
        internal void SetOptions(System.Collections.Generic.IEnumerable<int> source,int preferred)
        {
            options=source.Distinct().OrderBy(n=>n).ToArray();
            index=0; delta=0;
            for(int i=1;i<options.Length;i++)
                if(Math.Abs(options[i]-preferred)<Math.Abs(Value-preferred)) index=i;
            Text=Value.ToString(); Invalidate();
        }
        void MoveBy(int steps)
        {
            int next=Math.Max(0,Math.Min(options.Length-1,index+steps));
            if(next==index) return;
            index=next; Text=Value.ToString(); Invalidate();
            Changed(this);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            delta+=e.Delta;
            MoveBy(-delta/SystemInformation.MouseWheelScrollDelta);
            delta%=SystemInformation.MouseWheelScrollDelta;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left) return;
            Focus(); anchor=e.Y; moved=false; Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(!Capture || e.Button!=MouseButtons.Left) return;
            int steps=(anchor-e.Y)/Step;
            if(steps!=0) { moved=true; anchor-=steps*Step; MoveBy(steps); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left && !moved && ClientRectangle.Contains(e.Location)) {
                if(options.Length>1 && e.X>=Width-18) MoveBy(e.Y<Height/2 ? -1:1);
                else Changed(this);
            }
            Capture=false;
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if(key==Keys.Up || key==Keys.Down) { MoveBy(key==Keys.Up ? -1:1); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Outline(Width-1,Height-1,20)) using(var fill=new SolidBrush(Ui.Leaf)) g.FillPath(fill,path);
            TextRenderer.DrawText(g,Text+AccessibleName,Ui.Small,new Rectangle(2,0,Width-(options.Length==1 ? 4:17),Height),Ui.Accent,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            int x=Width-10;
            using(var pen=new Pen(Ui.Accent,1.4f)) {
                if(index>0) g.DrawLines(pen,new[]{new Point(x-3,13),new Point(x,10),new Point(x+3,13)});
                if(index+1<options.Length) g.DrawLines(pen,new[]{new Point(x-3,21),new Point(x,24),new Point(x+3,21)});
            }
        }
    }
    void SetHistoryDate(int y,int m,int d)
    {
        year.SetOptions(historyDays.Select(item=>item.Year),y);
        month.SetOptions(historyDays.Where(item=>item.Year==year.Value).Select(item=>item.Month),m);
        dayWheel.SetOptions(historyDays.Where(item=>item.Year==year.Value && item.Month==month.Value).Select(item=>item.Day),d);
    }
    void LocateHistory(DateWheel source)
    {
        if(source!=dayWheel) SetHistoryDate(year.Value,month.Value,dayWheel.Value);
        historyDelay.Stop(); historyDelay.Start();
    }
    void Error(Exception ex) { Ui.Prompt(Form.ActiveForm ?? this,"操作失败",ex.Message); }
    void UpdateHeading()
    {
        weekday.Visible=!searching;
        if(searching) { title.Text="搜索记录"; title.Width=272; return; }
        var culture=CultureInfo.GetCultureInfo("zh-CN");
        title.Text=date.ToString(date.Year==currentDay.Year ? "M月d日" : "yyyy年M月d日",culture);
        weekday.Text=date.ToString("dddd",culture);
        title.Width=TextRenderer.MeasureText(title.Text,title.Font).Width;
        weekday.Left=title.Right+2;
    }
    void LoadRows(int top=0, int selected=-1,string focusDay=null)
    {
        historyDelay.Stop();
        thumb.Hide();
        CancelSearch();
        bool tasks=!searching && tab==0, history=!searching && tab==2;
        UpdateHeading();
        prev.Enabled=date>DateTime.MinValue; next.Enabled=date<currentDay;
        today.Visible=next.Visible=prev.Visible=tasks; search.Invalidate();
        for(int i=0;i<3;i++) {
            tabs[i].Visible=!searching;
            bool active=i==Math.Min(tab,2);
            tabs[i].Font=active ? bold:Font; tabs[i].ForeColor=active ? Ui.Accent:Ui.Muted;
            tabs[i].BackColor=active ? Ui.Leaf:Color.White;
        }
        search.AccessibleName=searching ? "退出搜索":"搜索全部记录";
        submit.Visible=!history;
        if(!history) {
            year.Visible=month.Visible=dayWheel.Visible=false;
            historyDays=null;
        }
        box.Visible=searching;
        submit.Height=searching ? box.Height:tabs[0].Height;
        count.Visible=tasks;
        list.Top=searching ? box.Bottom+15:tabs[0].Bottom+18;
        empty.Top=list.Top+42;
        submit.Text=searching ? "搜索" : tab==1 ? "写备忘" : "添加任务";
        EndDrag(); list.Highlight(-1);
        count.Text=""; older.Visible=newer.Visible=false;
        if(searching) {
            list.Visible=empty.Visible=false; list.Items.Clear();
            if(query.Length>0) SearchRows(query,page,top,selected);
            return;
        }
        try {
            var rows=store.Read(tab,Day,"",page,currentDay.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            if(rows.Count==0 && page>0) { page--; rows=store.Read(tab,Day,"",page); }
            ShowRows(rows,top,selected,focusDay);
        } catch(Exception ex) { Error(ex); }
    }
    void CancelSearch()
    {
        if(pendingSearch==null) return;
        pendingSearch.Cancel(); pendingSearch.Dispose(); pendingSearch=null;
    }
    void SearchRows(string text,int number,int top,int selected)
    {
        var request=new CancellationTokenSource();
        var token=request.Token;
        pendingSearch=request;
        ThreadPool.QueueUserWorkItem(delegate {
            List<Entry> rows=null;
            Exception error=null;
            try { rows=store.Search(text,number,token); }
            catch(Exception ex) { error=ex; }
            // Do not depend on an ambient synchronization context to access WinForms controls.
            try {
                if(!token.IsCancellationRequested) BeginInvoke(new Action(delegate {
                    if(pendingSearch!=request || IsDisposed) return;
                    pendingSearch=null; request.Dispose();
                    if(error!=null) { Error(error); return; }
                    if(rows.Count==0 && number>0) { page--; LoadRows(top,selected); return; }
                    ShowRows(rows,top,selected,null);
                }));
            } catch(InvalidOperationException) { if(!token.IsCancellationRequested) throw; }
        });
    }
    void ShowRows(List<Entry> rows,int top,int selected,string focusDay)
    {
        bool tasks=!searching && tab==0, history=!searching && tab==2;
        list.BeginUpdate(); list.Items.Clear();
        try {
            bool more=rows.Count>Store.PageSize && (searching || tab==1 || tab==2);
            if(more) rows.RemoveAt(Store.PageSize);
            newer.Visible=page>0; older.Visible=more;
            list.Height=(page>0 || more ? newer.Top-6:ClientSize.Height-18)-list.Top;
            if(history) {
                year.Visible=month.Visible=dayWheel.Visible=rows.Count>0;
                if(rows.Count>0) {
                    bool refresh=historyDays==null;
                    if(refresh) historyDays=page==0 && !more
                        ? rows.ConvertAll(row=>DateTime.ParseExact(row.Day,"yyyy-MM-dd",CultureInfo.InvariantCulture))
                        : store.HistoryDays();
                    string target=focusDay ?? expandedDay;
                    if(target==null || !rows.Exists(row=>row.Day==target)) target=rows[0].Day;
                    var value=DateTime.ParseExact(target,"yyyy-MM-dd",CultureInfo.InvariantCulture);
                    if(refresh || value.Year!=year.Value || value.Month!=month.Value || value.Day!=dayWheel.Value)
                        SetHistoryDate(value.Year,value.Month,value.Day);
                }
                if(focusDay!=null) {
                    int header=rows.FindIndex(r=>r.Day==focusDay);
                    if(header>=0) {
                        int offset=selected<0 ? 1:Math.Min(selected-top,Math.Max(0,list.ClientSize.Height/54-2));
                        selected=header; top=Math.Max(0,header-offset);
                    }
                }
                if(expandedDay!=null) {
                    int header=rows.FindIndex(r=>r.Day==expandedDay);
                    if(header<0) expandedDay=null;
                    else rows.InsertRange(header+1,store.Read(3,expandedDay,"",0));
                }
            }
            completed=0;
            string previous=Day;
            foreach(var row in rows) {
                if(tasks && row.Day!=previous) {
                    row.Divider=DividerText(row.Day,date);
                    previous=row.Day;
                }
                list.Items.Add(row); if(row.Done) completed++;
            }
            if(rows.Count>0) { list.SelectedIndex=Math.Min(selected,rows.Count-1); list.TopIndex=Math.Min(top,rows.Count-1); }
            if(tasks) UpdateCount();
            empty.Text=searching ? "没有匹配的记录" : tasks ? "暂无任务" : tab==1 ? "暂无备忘" : "暂无记录";
            list.Visible=rows.Count>0; empty.Visible=rows.Count==0;
            MeasureVisible();
        } catch(Exception ex) { list.Visible=false; empty.Visible=true; empty.Text="读取失败"; Error(ex); }
        finally { list.EndUpdate(); }
    }
    void UpdateCount()
    {
        bool complete=completed>0 && completed==list.Items.Count;
        count.ForeColor=complete ? Ui.Accent:Ui.Muted;
        count.Text=complete ? "✔  全部完成":"已完成  "+completed+" / "+list.Items.Count;
    }
    internal static string DividerText(string day,DateTime today)
    {
        var source=DateTime.ParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        int age=(today-source).Days;
        return (age==1 ? "昨天" : age==2 ? "前天" : source.ToString("yyyy年M月d日",CultureInfo.InvariantCulture))+"遗留";
    }
    const int LB_SETITEMHEIGHT=0x1a0;
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern IntPtr SendMessage(IntPtr handle,int message,int wParam,int lParam);
    const TextFormatFlags Wrap=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl|TextFormatFlags.NoPadding;
    readonly int lineHeight=TextRenderer.MeasureText("日",Ui.Body,new Size(300,0),Wrap).Height;
    int BodyLeft(Entry row) { return (tab==2 && !searching ? 16:0)+(row.Note ? 10:36); }
    int BodyWidth(Entry row) { return Math.Max(1,list.Width-BodyLeft(row)-8-(row.Pictures>0 ? 42:0)); }
    int MeasureRow(int i)
    {
        var row=(Entry)list.Items[i];
        if(row.Id=="") return 54;
        int width=BodyWidth(row);
        if(row.MeasuredWidth!=width) {
            row.BodyHeight=TextRenderer.MeasureText(row.Body,Font,new Size(width,0),Wrap).Height;
            row.MeasuredWidth=width;
        }
        int height=Math.Min(short.MaxValue,54+Math.Max(0,row.BodyHeight-lineHeight)+(row.Divider==null ? 0:28));
        if(height!=list.GetItemHeight(i)) {
            SendMessage(list.Handle,LB_SETITEMHEIGHT,i,height);
            list.Invalidate();
        }
        return height;
    }
    void MeasureVisible()
    {
        if(resizing || !list.IsHandleCreated || list.Items.Count==0) return;
        int remaining=list.ClientSize.Height;
        for(int i=list.TopIndex;i>=0 && i<list.Items.Count && remaining>0;i++) remaining-=MeasureRow(i);
    }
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
        bool group=row.Id=="", open=group && row.Day==expandedDay;
        bool detail=tab==2 && !searching && !group;
        bool selected=(e.State&DrawItemState.Selected)!=0 && list.HotRow<0 && !group;
        using(var brush=new SolidBrush(selected ? Ui.Paper:Color.White)) g.FillRectangle(brush,r);
        if(e.Index==list.HotRow || open) {
            var state=g.Save(); g.TranslateTransform(r.X,r.Y); g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Outline(r.Width-1,r.Height-1,20)) using(var brush=new SolidBrush(Ui.Leaf)) g.FillPath(brush,path);
            g.Restore(state);
        }

        int x=r.Left+(group ? 6:BodyLeft(row));
        if(detail) { r.X+=16; r.Width-=16; }
        bool meta=searching || row.Note;
        int center=meta ? 16:27;
        if(!group && !row.Note) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var check=new Rectangle(r.Left+5,r.Top+center-10,19,19);
            if(row.Done) {
                using(var brush=new SolidBrush(Ui.Accent)) g.FillEllipse(brush,check);
                using(var pen=new Pen(Color.White,2)) g.DrawLines(pen,new[]{new Point(check.Left+4,check.Top+9),new Point(check.Left+8,check.Top+13),new Point(check.Left+15,check.Top+5)});
            } else using(var border=new Pen(Color.FromArgb(137,163,152),1.5f)) g.DrawEllipse(border,check);
            g.SmoothingMode=SmoothingMode.None;
        } else if(row.Note && row.Starred) {
            var state=g.Save(); g.TranslateTransform(r.Left+1,r.Top+2); g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Outline(r.Width-3,r.Height-5,20)) using(var pen=new Pen(Color.FromArgb(111,170,154),1.5f))
                g.DrawPath(pen,path);
            g.Restore(state);
        }
        if(e.Index==dragTo && dragTo!=dragFrom) {
            int y=dragTo>dragFrom ? r.Bottom-2:r.Top+1;
            using(var pen=new Pen(Ui.Accent,2)) g.DrawLine(pen,4,y,r.Right-5,y);
        }
        if(row.Pictures>0) {
            var state=g.Save(); g.TranslateTransform(r.Right-42,r.Top+center-6); g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(Ui.Accent,1.4f)) using(var path=Outline(16,12,5)) {
                g.DrawPath(pen,path); g.DrawEllipse(pen,3,2.5f,2,2);
                g.DrawLines(pen,new[]{new Point(2,10),new Point(6,7),new Point(8,9),new Point(12,5),new Point(16,9)});
            }
            g.Restore(state);
            TextRenderer.DrawText(g,row.Pictures.ToString(),Ui.Small,new Rectangle(r.Right-22,r.Top+center-10,14,20),Ui.Accent,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        if(!group) {
            var body=new Rectangle(x,r.Top+center-lineHeight/2,BodyWidth(row),r.Height-54+lineHeight);
            TextRenderer.DrawText(g,row.Body,row.Done ? crossed:Font,body,row.Done ? Ui.Muted:Ui.Ink,Wrap);
            if(meta) TextRenderer.DrawText(g,row.Day+(row.Note ? "   备忘":"   任务"),Ui.Small,new Rectangle(x,r.Bottom-26,r.Right-x,21),Ui.Muted,flags);
        } else {
            TextRenderer.DrawText(g,row.Day,open ? bold:Font,new Rectangle(x,r.Top,r.Right-x-8,54),open ? Ui.Accent:Ui.Ink,flags);
            TextRenderer.DrawText(g,row.Body,Font,new Rectangle(120,r.Top,r.Width-152,54),Ui.Muted,flags|TextFormatFlags.Right);
            var state=g.Save(); g.TranslateTransform(r.Right-16,r.Top+27); g.SmoothingMode=SmoothingMode.AntiAlias;
            if(open) g.RotateTransform(90);
            using(var pen=new Pen(open ? Ui.Accent:Ui.Muted,1.5f)) g.DrawLines(pen,new[]{new Point(-2,-4),new Point(2,0),new Point(-2,4)});
            g.Restore(state);
        }
    }
    int DropTarget(Point p)
    {
        int i=list.RowAt(p);
        if(i<0) return -1;
        var a=(Entry)list.Items[dragFrom]; var b=(Entry)list.Items[i];
        return a.Note==b.Note && (a.Note ? a.Starred==b.Starred:a.Day==b.Day) ? i:-1;
    }
    void EndDrag()
    {
        hold.Stop(); pressed=-1;
        if(dragFrom<0) return;
        list.Highlight(-1);
        dragFrom=dragTo=-1; list.Capture=false; list.Cursor=Cursors.Default; list.Invalidate();
    }
    void RowClick(object sender,MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left || dragFrom>=0 || pressed<0) return;
        hold.Stop();
        if(list.RowAt(e.Location)!=pressed) return;
        var row=(Entry)list.Items[pressed];
        OpenRow(pressed,!row.Note && e.X<(tab==2 && !searching ? 48:32),false);
    }
    void OpenRow(int i,bool toggle,bool delete)
    {
        if(i<0) return;
        Entry row=(Entry)list.Items[i]; int top=list.TopIndex;
        if(row.Id=="") {
            if(delete) return;
            expandedDay=expandedDay==row.Day ? null:row.Day;
            LoadRows(top,i,row.Day); return;
        }
        try {
            if(delete) { if(!Remove(row)) return; }
            else if(toggle) {
                store.Toggle(row);
                if(!row.Note && (searching || tab==0)) {
                    row.Done=!row.Done;
                    if(!searching) { completed+=row.Done ? 1:-1; UpdateCount(); }
                    list.Invalidate(list.GetItemRectangle(i));
                    return;
                }
                if(row.Note && (tab!=2 || searching)) { page=0; LoadRows(); return; }
            }
            else if(!Editor(row)) return;
            LoadRows(top,i);
        } catch(Exception ex) { Error(ex); }
    }
    bool Remove(Entry row)
    {
        if(!Ui.Prompt(Form.ActiveForm ?? this,row.Note ? "删除这条备忘？":"删除这项任务？","删除后无法恢复。",true)) return false;
        store.Delete(row); historyDays=null; return true;
    }
    sealed class BodyTextBox : TextBox
    {
        const int EM_GETFIRSTVISIBLELINE=0xce, EM_GETLINECOUNT=0xba, EM_LINESCROLL=0xb6;
        ScrollThumb thumb;
        int wheelDelta,pageLines;
        int FirstLine { get { return SendMessage(Handle,EM_GETFIRSTVISIBLELINE,0,0).ToInt32(); } }
        int LineCount { get { return SendMessage(Handle,EM_GETLINECOUNT,0,0).ToInt32(); } }
        internal void InitBody(string body)
        {
            // Measure once using the native edit's line spacing, not Font.Height.
            Text="a\r\nb";
            int spacing=Math.Max(1,GetPositionFromCharIndex(3).Y-GetPositionFromCharIndex(0).Y);
            pageLines=Math.Max(1,(Height+spacing/2)/spacing);
            Height=pageLines*spacing;
            Top=(Parent.Height-Height)/2;
            Text=body;
            thumb=new ScrollThumb(this,ScrollWheel,Seek,ShowThumb);
        }
        void Seek(double fraction) { ScrollLines((int)Math.Round(fraction*(LineCount-pageLines))-FirstLine); }
        void ScrollLines(int lines) { if(lines!=0) SendMessage(Handle,EM_LINESCROLL,0,lines); }
        void ScrollWheel(int delta) { ScrollLines(-WheelLines(ref wheelDelta,delta,pageLines)); }
        void ShowThumb()
        {
            int count=LineCount;
            thumb.Position(FirstLine,count-pageLines,count);
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x20a) { // WM_MOUSEWHEEL without WS_VSCROLL
                ScrollWheel(unchecked((short)(m.WParam.ToInt64()>>16)));
                return;
            }
            base.WndProc(ref m);
            // Reflected EN_VSCROLL also covers keyboard and selection scrolling.
            if(m.Msg==0x2111 && (m.WParam.ToInt64()>>16)==0x602 && thumb!=null) ShowThumb();
        }
        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if(thumb!=null && thumb.Visible) ShowThumb();
        }
    }
    bool Editor(Entry row)
    {
        bool note=row==null ? tab==1:row.Note;
        string heading=(row==null ? "新建":"编辑")+(note ? "备忘":"任务");
        string day=row!=null ? row.Day : note ? Store.Today:Day;
        using(var dialog=Ui.Dialog(heading,note ? 311:295)) {
            dialog.Width=464;
            int right=dialog.ClientSize.Width-24;
            var dateLabel=new Label { Text=day,
                ForeColor=Ui.Muted, Font=Ui.Small, TextAlign=ContentAlignment.MiddleRight };
            dateLabel.SetBounds(right-160,18,160,28); dialog.Controls.Add(dateLabel);
            var panel=new Panel();
            panel.SetBounds(24,62,right-24,dialog.ClientSize.Height-142); dialog.Controls.Add(panel);
            var text=new BodyTextBox { Multiline=true,AcceptsReturn=true,WordWrap=true,
                MaxLength=note ? 32000:500,BorderStyle=BorderStyle.None,ForeColor=Ui.Ink,AccessibleName=heading };
            text.SetBounds(12,12,panel.Width-27,panel.Height-24);
            Ui.Field(panel,text); text.InitBody(row==null ? "":row.Body);
            var save=Ui.ActionButton("保存",right-84,dialog.ClientSize.Height-58,84,true);
            var cancel=Ui.ActionButton("取消",save.Left-92,save.Top,84); cancel.DialogResult=DialogResult.Cancel;
            var remove=Ui.ActionButton("删除",12,save.Top,58); remove.ForeColor=Ui.Danger; remove.Visible=row!=null;
            var add=Ui.ActionButton("添加图片",row==null ? 12:82,save.Top,88); add.ForeColor=Ui.Accent;
            var strip=new PictureStrip(store,dialog,add);
            strip.SetBounds(24,panel.Bottom+10,panel.Width,64);
            dialog.Controls.AddRange(new Control[]{save,cancel,remove,add,strip}); dialog.CancelButton=cancel; dialog.AcceptButton=save;
            int height=dialog.Height;
            Action layout=delegate {
                dialog.Height=height+(strip.Items.Count==0 ? 0:78);
                save.Top=cancel.Top=remove.Top=add.Top=dialog.Height-58;
                if(dialog.Visible) dialog.Location=Fit(Screen.FromControl(dialog).WorkingArea,dialog.Size,dialog.Location);
            };
            strip.ControlAdded+=delegate { layout(); };
            strip.ControlRemoved+=delegate { if(!dialog.Disposing) layout(); };
            if(row!=null && row.Pictures>0) foreach(var picture in store.Pictures(row.Id)) strip.Add(picture);
            text.Select(text.TextLength,0);
            dialog.Shown+=delegate { text.Focus(); text.Select(text.TextLength,0); };
            remove.Click+=delegate { try { if(Remove(row)) dialog.DialogResult=DialogResult.OK; } catch(Exception ex) { Error(ex); } };
            save.Click+=delegate {
                string body=text.Text.Trim(); if(body=="") { text.Focus(); return; }
                try {
                    store.Save(row,day,note,body,strip.Items,strip.Removed);
                    dialog.DialogResult=DialogResult.OK;
                } catch(Exception ex) { Error(ex); }
            };
            return dialog.ShowDialog(this)==DialogResult.OK;
        }
    }
}
