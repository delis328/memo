using System;
using System.Drawing;
using System.IO;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

class Sheet : Form
{
    protected bool resizable;
    Point start, origin;
    bool moving, dragged;
    public Sheet()
    {
        MaximizeBox=false;
        FormBorderStyle=FormBorderStyle.None;
        DoubleBuffered=true;
        ResizeRedraw=true;
        Ui.Apply(this);
    }
    protected static GraphicsPath Outline(int w,int h,int d)
    {
        var path=new GraphicsPath();
        path.AddArc(0,0,d,d,180,90); path.AddArc(w-d,0,d,d,270,90);
        path.AddArc(w-d,h-d,d,d,0,90); path.AddArc(0,h-d,d,d,90,90);
        path.CloseFigure(); return path;
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        if(WindowState==FormWindowState.Maximized) {
            // WinForms finishes assigning WindowState after this resize notification.
            BeginInvoke(new Action(delegate {
                if(WindowState==FormWindowState.Maximized) WindowState=FormWindowState.Normal;
            }));
            return;
        }
        base.OnSizeChanged(e);
        if(Width<40 || Height<40) return;
        using(var path=Outline(Width,Height,36)) Region=new Region(path);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(Width<40 || Height<40) return;
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Outline(Width-1,Height-1,36)) using(var pen=new Pen(Color.FromArgb(153,180,169),1.5f)) e.Graphics.DrawPath(pen,path);
    }
    protected override void WndProc(ref Message m)
    {
        // Reject SC_MAXIMIZE even when sent by the shell rather than our controls.
        if(m.Msg==0x112 && (m.WParam.ToInt64() & 0xfff0)==0xf030) { m.Result=IntPtr.Zero; return; }
        base.WndProc(ref m);
        if(m.Msg!=0x84 || !resizable || WindowState!=FormWindowState.Normal) return; // WM_NCHITTEST
        var p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
        bool l=p.X<7,r=p.X>=Width-7,t=p.Y<7,b=p.Y>=Height-7;
        if(l || r || t || b) m.Result=(IntPtr)(t ? (l ? 13:r ? 14:12):b ? (l ? 16:r ? 17:15):l ? 10:11);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left || e.Y>46 || WindowState!=FormWindowState.Normal) return;
        start=PointToScreen(e.Location); origin=Location; dragged=false; Capture=true; moving=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(!moving || !Capture || e.Button!=MouseButtons.Left) return;
        var p=PointToScreen(e.Location);
        if(!dragged && Math.Abs(p.X-start.X)<4 && Math.Abs(p.Y-start.Y)<4) return;
        dragged=true;
        Location=new Point(origin.X+p.X-start.X,origin.Y+p.Y-start.Y);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(!moving || e.Button!=MouseButtons.Left) return;
        moving=false; Capture=false;
        if(dragged) { var p=PointToScreen(e.Location); Dropped(Screen.FromPoint(p).WorkingArea,p); }
    }
    internal static Point Fit(Rectangle area,Size size,Point p)
    {
        return new Point(Math.Max(area.Left,Math.Min(area.Right-size.Width,p.X)),Math.Max(area.Top,Math.Min(area.Bottom-size.Height,p.Y)));
    }
    internal virtual void Dropped(Rectangle area,Point pointer) { Location=Fit(area,Size,Location); }
}

partial class Memo
{
    internal readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip trayMenu=new ContextMenuStrip();
    Form badge;
    bool returnToBadge;
    const int BadgeSize=40;
    void InitWindow(string dataDir,string startupDir)
    {
        resizable=true;
        foreach(Control c in Controls) c.Top+=34;
        Paint+=delegate(object sender,PaintEventArgs e) {
            e.Graphics.DrawIcon(Icon,new Rectangle(22,14,20,20));
            TextRenderer.DrawText(e.Graphics,"日笺",Ui.Small,new Point(48,15),Ui.Muted);
            using(var pen=new Pen(Color.FromArgb(211,224,217),4)) {
                pen.StartCap=pen.EndCap=LineCap.Round;
                e.Graphics.DrawLine(pen,Width/2-17,24,Width/2+17,24);
            }
        };
        string pinnedFile=Path.Combine(dataDir,"pinned");
        var pinItem=new ToolStripMenuItem("窗口置顶") { Name="pin" };
        var pin=Ui.ActionButton("",Width-122,8,34);
        pin.Height=34; pin.Anchor=RightTop; Controls.Add(pin); pin.Name="pin";
        Action<bool> applyPin=delegate(bool active) {
            TopMost=active; pinItem.Checked=active;
            pin.AccessibleName=active ? "取消置顶":"窗口置顶";
            pin.BackColor=active ? Ui.Leaf:Color.White;
            pin.Invalidate();
        };
        applyPin(File.Exists(pinnedFile));
        EventHandler togglePin=delegate {
            try {
                if(TopMost) File.Delete(pinnedFile);
                else File.WriteAllText(pinnedFile,"1");
                applyPin(!TopMost);
            } catch(Exception ex) { Error(ex); }
        };
        pin.Click+=togglePin; pinItem.Click+=togglePin;
        pin.Paint+=delegate(object sender,PaintEventArgs e) {
            var g=e.Graphics; var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(17,17);
            if(!TopMost) g.RotateTransform(35);
            var head=new Point[]{new Point(-4,-7),new Point(4,-7),new Point(3,-5),new Point(3,-1),
                new Point(6,2),new Point(-6,2),new Point(-3,-1),new Point(-3,-5)};
            using(var pen=new Pen(TopMost ? Ui.Accent:Ui.Muted,1.5f)) {
                pen.LineJoin=LineJoin.Round;
                if(TopMost) using(var fill=new SolidBrush(Ui.Accent)) g.FillPolygon(fill,head);
                g.DrawPolygon(pen,head); g.DrawLine(pen,0,2,0,8);
            }
            g.Restore(state);
        };
        var minimize=Btn("",Width-86,8,34,delegate {
            if(returnToBadge) {
                badge.Location=Fit(Screen.FromControl(badge).WorkingArea,badge.Size,badge.Location);
                badge.Show();
            }
            Hide();
        },true);
        minimize.Name="minimize";
        var close=Btn("",Width-50,8,34,CloseFromButton,true); close.Name="close";
        minimize.AccessibleName="最小化到托盘";
        close.AccessibleName="关闭窗口";
        minimize.Paint+=delegate(object s,PaintEventArgs e) { using(var p=new Pen(Ui.Muted,1.5f)) e.Graphics.DrawLine(p,11,17,23,17); };
        close.Paint+=delegate(object s,PaintEventArgs e) {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var p=new Pen(Ui.Muted,1.5f)) { e.Graphics.DrawLine(p,12,12,22,22); e.Graphics.DrawLine(p,22,12,12,22); }
        };
        trayMenu.Items.Add(pinItem);
        var startup=new ToolStripMenuItem("开机自启") { Name="startup", Enabled=!String.IsNullOrEmpty(startupDir) };
        string link=Path.Combine(startupDir,"DailyMemo-日笺.lnk");
        startup.Checked=startup.Enabled && File.Exists(link);
        trayMenu.Opening+=delegate { startup.Checked=startup.Enabled && File.Exists(link); };
        startup.Click+=delegate {
            try {
                if(File.Exists(link)) File.Delete(link);
                else {
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                    dynamic shortcut=shell.CreateShortcut(link);
                    shortcut.TargetPath=Application.ExecutablePath;
                    shortcut.WorkingDirectory=Application.StartupPath;
                    shortcut.Save();
                }
            } catch(Exception ex) { Error(ex); }
            startup.Checked=File.Exists(link);
        };
        trayMenu.Items.Add(startup);
        closeFile=Path.Combine(dataDir,"close-action");
        var behavior=new ToolStripMenuItem("点击关闭按钮时") { Name="closeAction" };
        behavior.DropDownItems.Add(exitChoice); behavior.DropDownItems.Add(trayChoice);
        exitChoice.Click+=delegate { SaveCloseAction(false); };
        trayChoice.Click+=delegate { SaveCloseAction(true); };
        trayMenu.Items.Add(behavior);
        if(File.Exists(closeFile)) {
            string action=File.ReadAllText(closeFile);
            exitChoice.Checked=action=="exit"; trayChoice.Checked=action=="tray";
        }
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("检查更新    "+Updates.Label,null,delegate { CheckUpdates(); }).Name="updates";
        trayMenu.Items.Add("退出日笺",null,delegate { if(Enabled) Close(); }).Name="exit";
        if(!SystemInformation.HighContrast) {
            var renderer=new TrayRenderer();
            renderer.Apply(trayMenu);
            renderer.Apply(behavior.DropDown);
        }
        tray.Icon=Icon; tray.ContextMenuStrip=trayMenu;
        tray.MouseClick+=delegate(object s,MouseEventArgs e) { if(e.Button==MouseButtons.Left) RestoreSheet(); };
        Shown+=delegate { tray.Visible=true; };
    }
    sealed class TrayRenderer : ToolStripSystemRenderer
    {
        internal void Apply(ToolStripDropDown menu)
        {
            menu.Renderer=this; menu.Font=Ui.Body; menu.BackColor=Color.White; menu.ForeColor=Ui.Ink;
            menu.Padding=new Padding(0,6,0,6);
            foreach(ToolStripItem item in menu.Items)
                if(item is ToolStripMenuItem) item.Padding=new Padding(4,7,10,7);
            menu.SizeChanged+=delegate {
                if(menu.Width<24 || menu.Height<24) return;
                using(var path=Outline(menu.Width,menu.Height,22)) menu.Region=new Region(path);
            };
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Outline(e.ToolStrip.Width-1,e.ToolStrip.Height-1,22))
            using(var pen=new Pen(Color.FromArgb(153,180,169))) e.Graphics.DrawPath(pen,path);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if(!e.Item.Selected || !e.Item.Enabled) return;
            var g=e.Graphics; var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias; g.TranslateTransform(4,1);
            using(var path=Outline(e.ToolStrip.Width-8,e.Item.Height-2,16))
            using(var brush=new SolidBrush(Ui.Leaf)) g.FillPath(brush,path);
            g.Restore(state);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            int x=e.ImageRectangle.Left+e.ImageRectangle.Width/2,y=e.Item.Height/2;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(Ui.Accent,2)) e.Graphics.DrawLines(pen,new[]{new Point(x-4,y),new Point(x-1,y+3),new Point(x+5,y-4)});
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using(var pen=new Pen(Color.FromArgb(217,228,221))) e.Graphics.DrawLine(pen,12,e.Item.Height/2,e.ToolStrip.Width-12,e.Item.Height/2);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            int x=e.Item.Owner.Width-18,y=e.Item.Height/2;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(Ui.Accent,1.5f)) e.Graphics.DrawLines(pen,new[]{new Point(x-2,y-4),new Point(x+2,y),new Point(x-2,y+4)});
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextRectangle=new Rectangle(e.TextRectangle.X,0,e.TextRectangle.Width,e.Item.Height);
            e.TextColor=!e.Item.Enabled ? Ui.Muted:e.Item.Selected ? Ui.Accent:Ui.Ink;
            base.OnRenderItemText(e);
        }
    }
    string closeFile;
    readonly ToolStripMenuItem exitChoice=new ToolStripMenuItem("退出程序");
    readonly ToolStripMenuItem trayChoice=new ToolStripMenuItem("最小化到托盘");
    bool SaveCloseAction(bool hide)
    {
        try { File.WriteAllText(closeFile,hide ? "tray":"exit"); }
        catch(Exception ex) { Error(ex); return false; }
        exitChoice.Checked=!hide; trayChoice.Checked=hide; return true;
    }
    void CloseFromButton()
    {
        if(!exitChoice.Checked && !trayChoice.Checked) {
            using(var dialog=Ui.Dialog("点击关闭按钮时",166)) {
                var message=new Label { Text="将记住这次选择，可在托盘右键菜单中更改。", ForeColor=Ui.Muted, AutoSize=true, Left=20, Top=56 };
                var cancel=Ui.ActionButton("取消",16,106,68); cancel.DialogResult=DialogResult.Cancel;
                var exit=Ui.ActionButton("退出程序",152,106,96); exit.DialogResult=DialogResult.No;
                var hide=Ui.ActionButton("最小化到托盘",258,106,142,true); hide.DialogResult=DialogResult.Yes;
                dialog.Controls.AddRange(new Control[]{message,cancel,exit,hide}); dialog.CancelButton=cancel;
                var result=dialog.ShowDialog(this);
                if(result!=DialogResult.Yes && result!=DialogResult.No) return;
                if(!SaveCloseAction(result==DialogResult.Yes)) return;
            }
        }
        if(trayChoice.Checked) Hide(); else Close();
    }
    internal static Point RestorePoint(Rectangle area,Size size,Rectangle icon)
    {
        return Fit(area,size,new Point(icon.Left+(icon.Width-size.Width)/2,icon.Top));
    }
    internal void RestoreSheet(bool fromBadge=false)
    {
        if(!Enabled) return;
        if(!Visible) {
            returnToBadge=fromBadge;
            Controls["minimize"].AccessibleName=fromBadge ? "最小化到浮标":"最小化到托盘";
        }
        if(badge!=null && badge.Visible) {
            var area=Screen.FromControl(badge).WorkingArea;
            Size=new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
            Location=RestorePoint(area,Size,badge.Bounds);
            badge.Hide();
        }
        if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
        Show(); Activate();
    }
    internal static Point? DockPoint(Rectangle area,Rectangle bounds,Point p)
    {
        int x=p.X-BadgeSize/2,y=p.Y-BadgeSize/2;
        if(bounds.Left<=area.Left+6) x=area.Left;
        else if(bounds.Right>=area.Right-6) x=area.Right-BadgeSize;
        else if(bounds.Top<=area.Top+6) y=area.Top;
        else if(bounds.Bottom>=area.Bottom-6) y=area.Bottom-BadgeSize;
        else return null;
        return Fit(area,new Size(BadgeSize,BadgeSize),new Point(x,y));
    }
    internal override void Dropped(Rectangle area,Point pointer)
    {
        var target=DockPoint(area,Bounds,pointer);
        if(!target.HasValue) return;
        if(badge==null) CreateBadge();
        badge.Location=target.Value;
        badge.Show(); Hide();
    }
    void CreateBadge()
    {
        badge=new BadgeWindow { Name="edgeBadge", FormBorderStyle=FormBorderStyle.None, StartPosition=FormStartPosition.Manual,
            ShowInTaskbar=false, MinimumSize=new Size(BadgeSize,BadgeSize), MaximumSize=new Size(BadgeSize,BadgeSize), TopMost=true, Cursor=Cursors.Hand,
            ContextMenuStrip=trayMenu, BackColor=Ui.Accent, Text="展开日笺" };
        badge.Size=new Size(BadgeSize,BadgeSize);
        Point offset=Point.Empty,press=Point.Empty;
        bool dragging=false,held=false;
        badge.MouseDown+=delegate(object s,MouseEventArgs e) {
            if(e.Button!=MouseButtons.Left) return;
            press=badge.PointToScreen(e.Location); offset=e.Location; dragging=false; held=true; badge.Capture=true;
        };
        badge.MouseMove+=delegate(object s,MouseEventArgs e) {
            if(!held || !badge.Capture || e.Button!=MouseButtons.Left) return;
            Point p=badge.PointToScreen(e.Location);
            if(!dragging && Math.Abs(p.X-press.X)<4 && Math.Abs(p.Y-press.Y)<4) return;
            dragging=true;
            badge.Location=Fit(Screen.FromPoint(p).WorkingArea,badge.Size,new Point(p.X-offset.X,p.Y-offset.Y));
        };
        badge.MouseUp+=delegate(object s,MouseEventArgs e) {
            if(e.Button!=MouseButtons.Left || !held) return;
            held=false; badge.Capture=false;
            if(!dragging) RestoreSheet(true);
        };
        badge.FormClosing+=delegate(object s,FormClosingEventArgs e) {
            if(e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; RestoreSheet(); }
        };
    }
}

// A window region clips pixels to on/off. Supply the native 40 px image with per-pixel alpha instead.
sealed class BadgeWindow : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct Blend { public byte operation,flags,opacity,alpha; }
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,IntPtr pos,ref Size size,IntPtr src,ref Point origin,int key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    protected override CreateParams CreateParams
    {
        get { var cp=base.CreateParams; cp.ExStyle|=0x80000; return cp; } // WS_EX_LAYERED
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using(var stream=typeof(BadgeWindow).Assembly.GetManifestResourceStream("Badge.png"))
        using(var image=new Bitmap(stream)) {
            var size=image.Size; var origin=Point.Empty;
            var blend=new Blend { opacity=255,alpha=1 };
            var bitmap=image.GetHbitmap(Color.FromArgb(0));
            var dc=CreateCompatibleDC(IntPtr.Zero);
            var old=SelectObject(dc,bitmap);
            try {
                if(!UpdateLayeredWindow(Handle,IntPtr.Zero,IntPtr.Zero,ref size,dc,ref origin,0,ref blend,2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            } finally {
                SelectObject(dc,old); DeleteDC(dc); DeleteObject(bitmap);
            }
        }
    }
}
