using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
class Checks
{
    static void Assert(bool ok) { if(!ok) throw new Exception("check failed"); }
    static void Capture(Form f,string name)
    {
        using(var b=new Bitmap(f.Width,f.Height)) {
            f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));
            b.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void CheckHeading(Memo f,DateTime date,bool today=true)
    {
        var culture=System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
        string title=date.ToString(today || date.Year==DateTime.Today.Year ? "M月d日":"yyyy年M月d日",culture);
        bool heading=false,weekday=false;
        foreach(Control c in f.Controls) if(c is Label && c.Visible) {
            heading|=c.Text==title;
            weekday|=c.Text==date.ToString("dddd",culture);
        }
        if(!heading || !weekday) throw new Exception("Missing date or weekday");
    }
    static Button ButtonFor(Form f,string caption)
    {
        foreach(Control c in f.Controls) if(c is Button && c.Text==caption) return (Button)c;
        throw new Exception("Missing button: "+caption);
    }
    static void Mouse(Control f,string action,int x,int y)
    {
        typeof(Control).GetMethod("OnMouse"+action,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
            .Invoke(f,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,y,0)});
    }
    static void MouseForRow(ListBox list,int index,int offset)
    {
        var point=new IntPtr(((list.GetItemRectangle(index).Top+offset)<<16)|14);
        SendMessage(list.Handle,0x201,new IntPtr(1),point);
        SendMessage(list.Handle,0x202,IntPtr.Zero,point);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr buttons,IntPtr point);
    static void RightClick(ListBox list,int y,int releaseY=-1)
    {
        SendMessage(list.Handle,0x204,new IntPtr(2),new IntPtr((y<<16)|100));
        SendMessage(list.Handle,0x205,IntPtr.Zero,new IntPtr(((releaseY<0 ? y:releaseY)<<16)|100));
    }
    static void CheckHover(ListBox list,int i,int y,bool highlighted)
    {
        SendMessage(list.Handle,y<0 ? 0x2a3:0x200,IntPtr.Zero,new IntPtr((y<<16)|90));
        using(var image=new Bitmap(list.Width,list.Height)) {
            list.DrawToBitmap(image,list.ClientRectangle);
            var color=image.GetPixel(40,list.GetItemRectangle(i).Bottom-5);
            Assert((color.ToArgb()==Ui.Leaf.ToArgb())==highlighted);
        }
    }
    static void CreateEntry(Memo f,string button,string value,string preview,bool checkScroll=false)
    {
        bool multiline=false;
        f.BeginInvoke(new Action(delegate {
            var editor=Application.OpenForms[1];
            var text=(TextBox)editor.ActiveControl;
            Assert(text.ImeMode!=ImeMode.Disable && text.TextLength==0);
            int height=button=="写备忘" ? 145:129;
            multiline=text.Multiline && text.AcceptsReturn && text.WordWrap && Math.Abs(text.Height-height)<=12 && editor.Width<=464;
            Assert(editor.Height==height+166 && text.ScrollBars==ScrollBars.None);
            text.Text=value;
            Capture(editor,preview);
            if(checkScroll) CheckEditorScroll(editor,text);
            else { Roll(text,1); Assert(!text.Parent.Controls["scrollThumb"].Visible); }
            ButtonFor(editor,"保存").PerformClick();
        }));
        ButtonFor(f,button).PerformClick();
        Assert(multiline);
    }
    static void WaitUntil(Func<bool> ready)
    {
        var watch=Stopwatch.StartNew();
        while(!ready()) {
            if(watch.ElapsedMilliseconds>5000) throw new Exception("Timed out waiting for UI");
            Application.DoEvents(); Thread.Sleep(5);
        }
    }
    static void Roll(Control wheel,int steps)
    {
        var pt=wheel.PointToScreen(new Point(wheel.Width/2,wheel.Height/2));
        SendMessage(wheel.Handle,0x20a,new IntPtr((-120*steps)<<16),new IntPtr((pt.Y<<16)|(pt.X&65535)));
    }
    static void PickHistory(Memo f,DateTime day)
    {
        foreach(string name in new[]{"year","month","day"}) {
            var wheel=f.Controls[name];
            Assert(wheel.Visible && wheel.Top==ButtonFor(f,"历史").Top);
            int target=name=="year" ? day.Year:name=="month" ? day.Month:day.Day;
            int before;
            while((before=Int32.Parse(wheel.Text))!=target) {
                Roll(wheel,Math.Sign(target-before));
                Assert(Math.Abs(target-Int32.Parse(wheel.Text))<Math.Abs(target-before));
            }
        }
        foreach(Control c in f.Controls) if(c is ListBox) WaitForDay((ListBox)c,day.ToString("yyyy-MM-dd"));
        Assert(Application.OpenForms.Count==1);
    }
    static void WaitForDay(ListBox list,string day)
    {
        WaitUntil(()=>list.SelectedItem!=null && ((Entry)list.SelectedItem).Day==day);
    }
    static void CheckSparseDates(Memo f,ListBox list)
    {
        var year=f.Controls["year"]; var month=f.Controls["month"]; var day=f.Controls["day"];
        Assert(year.Text=="2022" && month.Text=="1" && day.Text=="3");
        Roll(day,-1); Assert(day.Text=="1"); WaitForDay(list,"2022-01-01");
        Roll(day,1); Assert(day.Text=="3");
        Roll(year,1); Assert(year.Text=="2023" && month.Text=="3" && day.Text=="7");
        Roll(month,1); Assert(month.Text=="9" && day.Text=="5");
        Assert(((Entry)list.SelectedItem).Day=="2022-01-01");
        Roll(day,1); Assert(day.Text=="14"); WaitForDay(list,"2023-09-14");
        var lower=new IntPtr(((day.Height-6)<<16)|(day.Width-8));
        SendMessage(day.Handle,0x201,new IntPtr(1),lower);
        SendMessage(day.Handle,0x202,IntPtr.Zero,lower);
        Assert(day.Text=="21"); WaitForDay(list,"2023-09-21");
        var upper=new IntPtr((3<<16)|20);
        SendMessage(day.Handle,0x201,new IntPtr(1),upper);
        Mouse(day,"Move",20,29);
        SendMessage(day.Handle,0x202,IntPtr.Zero,new IntPtr((29<<16)|20));
        Assert(day.Text=="14"); WaitForDay(list,"2023-09-14");
        Roll(month,-1); Roll(day,1); Assert(month.Text=="3" && day.Text=="7");
    }
    static void CheckPinnedTabs(Memo f)
    {
        var pin=(Button)f.Controls["pin"];
        pin.PerformClick();
        using(var outside=new Form { ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-5000,0) }) {
            foreach(string name in new[]{"历史","备忘","任务清单","prev","next","今天","search"}) {
                var button=(Button)f.Controls[name] ?? ButtonFor(f,name);
                f.Activate(); button.Focus();
                if(name!="search" && name!="next") button.PerformClick();
                Application.DoEvents();
                outside.Show(); outside.Activate(); Application.DoEvents();
                Assert(f.TopMost && !f.ContainsFocus);
                if(name=="今天") Capture(f,"preview-inactive-today");
                using(var image=new Bitmap(button.Width,button.Height)) {
                    button.DrawToBitmap(image,button.ClientRectangle);
                    foreach(int y in new[]{0,button.Height-1}) Assert(image.GetPixel(button.Width/2,y).R>=button.BackColor.R);
                }
            }
        }
        pin.PerformClick();
        Console.WriteLine("Pinned inactive tabs passed");
    }
    static void CheckEditorScroll(Form editor,TextBox text)
    {
        var thumb=text.Parent.Controls["scrollThumb"];
        var body=text.Text;
        int width=text.ClientSize.Width;
        Func<int> first=()=>SendMessage(text.Handle,0xce,IntPtr.Zero,IntPtr.Zero).ToInt32();
        int spacing=text.GetPositionFromCharIndex(text.GetFirstCharIndexFromLine(1)).Y-text.GetPositionFromCharIndex(0).Y;
        Assert(!thumb.Visible && first()==0 && spacing>0 && text.Height%spacing==0);
        Roll(text,1);
        Assert(first()>0 && thumb.Visible && thumb.Left>=text.Right && thumb.Right<=text.Parent.Width);
        Capture(editor,"preview-editor-scroll");
        int start=first(),center=thumb.Height/2;
        SendMessage(thumb.Handle,0x201,new IntPtr(1),new IntPtr((center<<16)|6));
        SendMessage(thumb.Handle,0x200,new IntPtr(1),new IntPtr(((center+text.Height)<<16)|6));
        SendMessage(thumb.Handle,0x202,IntPtr.Zero,new IntPtr((center<<16)|6));
        Assert(first()>start && thumb.Bottom==text.Bottom && text.ClientSize.Width==width);
        WaitUntil(()=>!thumb.Visible);
        Capture(editor,"preview-editor-idle");
        SendMessage(text.Handle,0x100,new IntPtr((int)Keys.PageUp),IntPtr.Zero);
        Assert(thumb.Visible && text.Text==body && text.ClientSize.Width==width);
        text.Text="短文"; Assert(!thumb.Visible); text.Text=body;
    }
    static void CheckScrollEdge(ListBox list,int direction)
    {
        list.Update();
        int top=list.TopIndex,invalidations=0;
        InvalidateEventHandler count=delegate { invalidations++; };
        list.Invalidated+=count;
        try {
            for(int i=0;i<10;i++) { Roll(list,direction); list.Update(); }
        } finally { list.Invalidated-=count; }
        if(list.TopIndex!=top || invalidations!=0)
            throw new Exception("Wheel at boundary: top="+top+" direction="+direction+" invalidations="+invalidations);
    }
    static void CheckScrollThumb(Form f,ListBox list)
    {
        var thumb=f.Controls["scrollThumb"];
        if(list.ClientSize.Width!=list.Width || thumb==null || thumb.Visible) throw new Exception("Persistent scrollbar");
        int width=list.ClientSize.Width;
        CheckScrollEdge(list,-1);
        Capture(f,"preview-scroll-idle");
        Roll(list,1); list.Update();
        Assert(list.TopIndex>0 && thumb.Visible && thumb.Left>=list.Right && list.ClientSize.Width==width);
        Capture(f,"preview-scroll-active");
        int top=thumb.Top,center=thumb.Height/2;
        SendMessage(thumb.Handle,0x201,new IntPtr(1),new IntPtr((center<<16)|6));
        SendMessage(thumb.Handle,0x200,new IntPtr(1),new IntPtr(((center+list.Height)<<16)|6));
        Assert(thumb.Top>top && thumb.Bottom==list.Bottom);
        list.Update();
        int end=list.Items.Count-1;
        Assert(((Entry)list.Items[end]).MeasuredWidth>0 && list.GetItemRectangle(end).Top<list.Height);
        CheckScrollEdge(list,1);
        SendMessage(thumb.Handle,0x200,new IntPtr(1),new IntPtr(((center-list.Height)<<16)|6));
        SendMessage(thumb.Handle,0x202,IntPtr.Zero,new IntPtr((center<<16)|6));
        Assert(list.TopIndex==0 && thumb.Top==list.Top);
        WaitUntil(()=>!thumb.Visible);
        Assert(list.ClientSize.Width==width);
    }
    static void CheckRowClicks(ListBox list,int x=90)
    {
        int bottom=list.GetItemRectangle(list.Items.Count-1).Bottom;
        Assert(bottom+40<list.ClientSize.Height);
        list.ClearSelected();
        foreach(int y in new[]{bottom,bottom+40,bottom-27}) {
            bool opened=false;
            list.BeginInvoke(new Action(delegate {
                if(Application.OpenForms.Count>1) { opened=true; Application.OpenForms[1].Close(); }
            }));
            var point=new IntPtr((y<<16)|x);
            SendMessage(list.Handle,0x201,new IntPtr(1),point);
            SendMessage(list.Handle,0x202,IntPtr.Zero,point);
            Application.DoEvents();
            Assert(opened==(y<bottom) && list.SelectedIndex==(y<bottom ? list.Items.Count-1:-1));
        }
        Console.WriteLine("Blank area ignored and row editor opened on content only");
    }
    static void Drag(ListBox list,int from,int to,bool hold=true,int x=90)
    {
        var start=new IntPtr(((list.GetItemRectangle(from).Bottom-27)<<16)|x);
        var end=new IntPtr(((list.GetItemRectangle(to).Bottom-27)<<16)|x);
        SendMessage(list.Handle,0x201,new IntPtr(1),start);
        Assert(list.Cursor!=Cursors.SizeNS);
        if(hold) {
            Thread.Sleep(410); Application.DoEvents();
            if(list.Cursor!=Cursors.SizeNS) throw new Exception("Long press did not start sorting");
        }
        SendMessage(list.Handle,0x200,new IntPtr(1),end);
        if(hold && from==0 && to==2) Capture(list.FindForm(),"preview-drag");
        bool opened=false;
        list.BeginInvoke(new Action(delegate {
            if(Application.OpenForms.Count>1) { opened=true; Application.OpenForms[1].Close(); }
        }));
        SendMessage(list.Handle,0x202,IntPtr.Zero,end);
        Application.DoEvents();
        Assert(!opened && list.Cursor==Cursors.Default);
    }
    static void CheckCancelledHold(ListBox list,bool sortable)
    {
        var point=new IntPtr(((list.GetItemRectangle(0).Bottom-27)<<16)|90);
        SendMessage(list.Handle,0x201,new IntPtr(1),point);
        Thread.Sleep(410); Application.DoEvents();
        Assert((list.Cursor==Cursors.SizeNS)==sortable);
        if(sortable) {
            bool done=((Entry)list.Items[0]).Done;
            RightClick(list,27);
            Assert(((Entry)list.Items[0]).Done==done);
        }
        list.Capture=false; Application.DoEvents();
        Assert(list.Cursor==Cursors.Default);
    }
    static void ChooseClose(Memo f,string option)
    {
        f.BeginInvoke(new Action(delegate {
            var prompt=Application.OpenForms[1]; Capture(prompt,"preview-close");
            ButtonFor(prompt,option).PerformClick();
        }));
        ((Button)f.Controls["close"]).PerformClick();
    }
    static void CheckWindow(Memo f,TextBox field)
    {
        var area=new Rectangle(-1600,0,1600,900);
        Assert(Memo.DockPoint(area,new Rectangle(-1600,80,464,616),new Point(-1450,100))==new Point(-1600,80));
        Assert(Memo.DockPoint(area,new Rectangle(-464,80,464,616),new Point(-300,100))==new Point(-40,80));
        Assert(Memo.DockPoint(area,new Rectangle(-900,0,464,616),new Point(-700,20))==new Point(-720,0));
        Assert(Memo.DockPoint(area,new Rectangle(-900,284,464,616),new Point(-700,304))==new Point(-720,860));
        Assert(!Memo.DockPoint(area,new Rectangle(-900,80,464,616),new Point(-700,100)).HasValue);
        var size=new Size(464,616);
        Assert(Memo.RestorePoint(area,size,new Rectangle(-1600,132,40,40))==new Point(-1600,132));
        Assert(Memo.RestorePoint(area,size,new Rectangle(-40,284,40,40))==new Point(-464,284));
        Assert(Memo.RestorePoint(area,size,new Rectangle(-800,860,40,40))==new Point(-1012,284));
        Assert(!f.Region.IsVisible(0,0) && f.Region.IsVisible(24,24));
        var pin=(Button)f.Controls["pin"];
        Assert(pin!=null && !f.TopMost && f.tray.Text=="");
        pin.PerformClick(); Assert(f.TopMost && pin.AccessibleName=="取消置顶");
        Capture(f,"preview-pinned");
        ChooseClose(f,"取消"); Assert(f.Visible);
        ChooseClose(f,"最小化到托盘"); Assert(!f.Visible); f.RestoreSheet();
        ((Button)f.Controls["close"]).PerformClick(); Assert(!f.Visible); f.RestoreSheet();
        foreach(Control c in f.Controls) if(c is Button && c.AccessibleName=="搜索全部记录") ((Button)c).PerformClick();
        field.Text="搜索内容";
        f.Opacity=0;
        var work=Screen.PrimaryScreen.WorkingArea;
        f.Location=new Point(work.Left+70,work.Top+60);
        Mouse(f,"Down",180,22); Mouse(f,"Move",110,22); Mouse(f,"Up",180,22);
        Assert(!f.Visible);
        var badge=Application.OpenForms["edgeBadge"];
        Assert(badge!=null && badge.Visible && badge.Left==work.Left && badge.TopMost);
        Assert(badge is BadgeWindow && badge.Region==null);
        using(var stream=typeof(Memo).Assembly.GetManifestResourceStream("Badge.png"))
        using(var icon=new Bitmap(stream)) {
            Assert(icon.Size==badge.Size && icon.GetPixel(0,0).A==0);
            int soft=0;
            for(int y=0;y<40;y++) for(int x=0;x<40;x++) {
                int a=icon.GetPixel(x,y).A; if(a>0 && a<255) soft++;
            }
            Assert(soft>40);
        }
        Assert(badge.Size==new Size(40,40));
        Mouse(badge,"Down",20,20); Mouse(badge,"Move",120,90); Mouse(badge,"Up",20,20);
        Assert(badge.Visible && !f.Visible && badge.Left==work.Left+100);
        var original=badge.Location;
        int expected=Math.Min(badge.Top,work.Bottom-f.Height);
        Mouse(badge,"Down",20,20); Mouse(badge,"Up",20,20);
        Assert(f.Top==expected);
        Assert(!badge.Visible && f.Visible && work.Contains(f.Bounds) && field.Visible && field.Text=="搜索内容");
        var minimize=(Button)f.Controls["minimize"];
        for(int i=0;i<2;i++) {
            minimize.PerformClick();
            if(f.Visible || !badge.Visible || badge.Location!=original) throw new Exception("Badge did not return to original position");
            Mouse(badge,"Down",20,20); Mouse(badge,"Up",20,20);
            Assert(f.Visible && !badge.Visible && field.Text=="搜索内容");
        }
        ((Button)f.Controls["close"]).PerformClick(); Assert(!f.Visible && !badge.Visible);
        f.RestoreSheet(); minimize.PerformClick(); Assert(!f.Visible && !badge.Visible);
        f.RestoreSheet(); Assert(f.Visible);
        var menu=f.tray.ContextMenuStrip.Items;
        Assert(menu["updates"].Text.Contains(Updates.Label));
        Assert(f.TopMost && ((ToolStripMenuItem)menu["pin"]).Checked); menu["pin"].PerformClick(); Assert(!f.TopMost && pin.AccessibleName=="窗口置顶");
        Assert(f.tray.Visible && f.tray.Icon!=null);
        Assert(!f.MaximizeBox);
        Mouse(f,"DoubleClick",180,22);
        var command=Message.Create(f.Handle,0x112,new IntPtr(0xf030),IntPtr.Zero);
        typeof(Sheet).GetMethod("WndProc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
            .Invoke(f,new object[]{command});
        Assert(f.WindowState==FormWindowState.Normal && f.Region!=null);
        f.WindowState=FormWindowState.Maximized; Application.DoEvents();
        Assert(f.WindowState==FormWindowState.Normal && work.Contains(f.Bounds));
        menu["pin"].PerformClick(); Assert(f.TopMost && pin.AccessibleName=="取消置顶");
        var startup=(ToolStripMenuItem)menu["startup"];
        Assert(!startup.Checked); startup.PerformClick(); Assert(startup.Checked);
        Assert(menu.Count==6 && menu[0].Name=="pin" && menu[1].Name=="startup");
        var popup=f.tray.ContextMenuStrip;
        var action=(ToolStripMenuItem)menu["closeAction"];
        popup.Opacity=action.DropDown.Opacity=0;
        popup.Show(Screen.PrimaryScreen.WorkingArea.Location);
        action.ShowDropDown();
        Assert(action.DropDown.Visible && Math.Abs(action.DropDown.Left-popup.Right)<=1);
        popup.Close();
        f.Hide();
        var click=typeof(NotifyIcon).GetMethod("OnMouseClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        click.Invoke(f.tray,new object[]{new MouseEventArgs(MouseButtons.Right,1,0,0,0)}); Assert(!f.Visible);
        click.Invoke(f.tray,new object[]{new MouseEventArgs(MouseButtons.Left,1,0,0,0)}); Assert(f.Visible);
        f.Hide(); f.tray.ContextMenuStrip.Items["exit"].PerformClick(); Assert(f.IsDisposed && badge.IsDisposed);
        Console.WriteLine("Edge, drag, restore, draft, maximize prevention and tray menu checks passed");
    }
    sealed class LimitedApi : HttpMessageHandler
    {
        internal int Code=403, Calls;
        internal string Location=Updates.Releases+"tag/"+Updates.Label;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(++Calls==1) {
                Assert(request.RequestUri.Host=="api.github.com");
                var limited=new HttpResponseMessage((System.Net.HttpStatusCode)Code);
                limited.Headers.Add("X-RateLimit-Remaining","0");
                return Task.FromResult(limited);
            }
            Assert(Calls==2 && request.RequestUri.AbsoluteUri==Updates.Releases+"latest");
            var redirect=new HttpResponseMessage(System.Net.HttpStatusCode.Found);
            if(Location!=null) redirect.Headers.Location=new Uri(Location);
            return Task.FromResult(redirect);
        }
        internal Updates.Release Run()
        {
            using(var client=new HttpClient(this)) return Updates.Check(client,CancellationToken.None).GetAwaiter().GetResult();
        }
    }
    static void CheckUpdates()
    {
        var limited=new LimitedApi();
        Assert(limited.Run()==null && limited.Calls==2);
        var newer=new LimitedApi { Code=429, Location=Updates.Releases+"tag/v0.10.0" }.Run();
        Assert(newer.tag_name=="v0.10.0" && newer.File==null);
        foreach(string location in new[]{null,"https://github.com/other/memo/releases/tag/v0.3.0",Updates.Releases+"tag/v0.10.0-beta"}) {
            try { new LimitedApi { Location=location }.Run(); throw new Exception("Invalid redirect accepted"); } catch(InvalidDataException) {}
        }
        const string json=@"{""tag_name"":""v0.10.0"",""draft"":false,""prerelease"":false,""assets"":[{""name"":""Memo.exe"",""state"":""uploaded"",""size"":123,""digest"":""sha256:HASH"",""browser_download_url"":""https://github.com/delis328/memo/releases/download/v0.10.0/Memo.exe""}]}";
        string valid=json.Replace("HASH",new string('a',64));
        Assert(Updates.Parse(valid).File.name=="Memo.exe");
        Assert(Updates.Parse(valid.Replace("v0.10.0",Updates.Label))==null);
        Assert(Updates.Parse(valid.Replace("v0.10.0","v0.2.0"))==null);
        foreach(string bad in new[]{json,valid.Replace("false","true"),valid.Replace("github.com","example.org"),
            valid.Replace("Memo.exe","Other.exe"),valid.Replace("v0.10.0","v0.10.0-beta"),valid.Replace("123","0")}) {
            try { Updates.Parse(bad); throw new Exception("Invalid release accepted"); } catch(InvalidDataException) {}
        }
        string path=Application.ExecutablePath;
        long size=new FileInfo(path).Length;
        foreach(string hash in new[]{"invalid",Updates.Hash(path)}) {
            try { Updates.Verify(path,"v0.10.0",hash,size); throw new Exception("Invalid executable accepted"); } catch(InvalidDataException) {}
        }
        Console.WriteLine("Release metadata, downgrade and integrity checks passed");
    }
    static void CheckPictures(string path,string dir)
    {
        const string day="2020-01-01";
        Picture first,second;
        using(var b=new Bitmap(1280,720)) using(var g=Graphics.FromImage(b)) {
            g.Clear(Ui.Paper); g.FillRectangle(Brushes.White,64,64,1152,592);
            g.DrawString("本周进度   /   交付清单",Ui.Heading,Brushes.Teal,120,110);
            for(int i=0;i<5;i++) g.FillRectangle(i%2==0 ? Brushes.Teal:Brushes.DarkSeaGreen,120,208+78*i,180+172*i,46);
            first=Picture.FromImage(b);
            g.Clear(Color.Bisque); g.FillEllipse(Brushes.Coral,410,130,460,460);
            second=Picture.FromImage(b);
        }
        try { Picture.Import(new byte[]{1,2,3}); throw new Exception("Invalid image accepted"); } catch(InvalidDataException) {}
        using(var s=new Store(path)) {
            s.Save(null,day,false,"核对进度",new[]{first,second},new string[0]);
            var task=s.DailyTasks(Store.Today)[0]; Assert(task.Pictures==2);
            var pics=s.Pictures(task.Id); Assert(pics.Count==2 && pics[0].Data==null);
            Assert(s.Read(3,day,"",0)[0].Pictures==2 && s.Search("进度",0,CancellationToken.None)[0].Pictures==2);
            s.Run("CREATE TEMP TRIGGER fail BEFORE INSERT ON attachments BEGIN SELECT RAISE(ABORT,'test'); END");
            try { s.Save(task,day,false,"失败",new[]{pics[1],first},new[]{pics[0].Id}); throw new Exception("Expected rollback"); }
            catch(InvalidOperationException ex) { Assert(ex.Message=="test"); }
            Assert(s.DailyTasks(Store.Today)[0].Body==task.Body && s.Pictures(task.Id).Count==2);
            s.Run("DROP TRIGGER fail");
            s.Save(task,day,false,task.Body,new[]{pics[1],first},new[]{pics[0].Id});
            Assert(s.Pictures(task.Id).Count==2 && s.Original(pics[0].Id)==null);
        }
        using(var s=new Store(path)) using(var f=new Memo(s,dir,dir)) {
            f.ShowInTaskbar=false; f.StartPosition=FormStartPosition.Manual; f.Location=new Point(-4000,0); f.Show();
            var task=s.DailyTasks(Store.Today)[0]; var pics=s.Pictures(task.Id);
            Assert(Convert.ToBase64String(s.Original(pics[0].Id))==Convert.ToBase64String(second.Data));
            Assert(Convert.ToBase64String(s.Original(pics[1].Id))==Convert.ToBase64String(first.Data));
            Capture(f,"preview-picture-task");
            f.BeginInvoke(new Action(delegate {
                var editor=Application.OpenForms[1]; var strip=(PictureStrip)editor.Controls["pictures"];
                int height=editor.Height;
                var file=Path.Combine(dir,"sample.png");
                try {
                    File.WriteAllBytes(file,first.Data);
                    strip.ImportFiles(new DataObject(DataFormats.FileDrop,new[]{file}));
                } finally { File.Delete(file); }
                using(var bitmap=new Bitmap(80,130)) strip.ImportFiles(new DataObject(DataFormats.Bitmap,bitmap));
                strip.Add(first); strip.Add(second);
                strip.Add(new Picture { Thumbnail=new byte[]{0,1} });
                Assert(editor.Height>height && strip.Controls.Count==5 && strip.Controls[4].Right<=strip.Width && !ButtonFor(editor,"添加图片").Enabled);
                Assert(strip.Controls[4].Text=="无预览");
                Capture(editor,"preview-picture-limit");
                try { strip.Add(first); throw new Exception("Picture limit exceeded"); } catch(InvalidDataException) {}
                for(int i=0;i<5;i++) ((Button)strip.Controls[0].Controls[0]).PerformClick();
                Assert(!strip.Visible && editor.Height==height && ButtonFor(editor,"添加图片").Enabled);
                ButtonFor(editor,"取消").PerformClick();
            }));
            ButtonFor(f,"添加任务").PerformClick();
            Assert(s.DailyTasks(Store.Today).Count==1);
            ButtonFor(f,"备忘").PerformClick();
            f.BeginInvoke(new Action(delegate {
                var editor=Application.OpenForms[1]; ((TextBox)editor.ActiveControl).Text="周会资料：核对各项交付进度，更新下周计划。";
                var strip=(PictureStrip)editor.Controls["pictures"];
                strip.Add(first); strip.Add(second); Capture(editor,"preview-pictures");
                ButtonFor(editor,"保存").PerformClick();
            }));
            ButtonFor(f,"写备忘").PerformClick();
            foreach(Control c in f.Controls) if(c is ListBox) {
                var list=(ListBox)c; RightClick(list,15); f.Width=452; list.Update();
                var note=(Entry)list.Items[0]; Assert(note.Pictures==2 && note.Starred);
                Capture(f,"preview-picture-note");
                foreach(string action in new[]{"取消","保存"}) {
                    f.BeginInvoke(new Action(delegate {
                        var editor=Application.OpenForms[1]; var strip=(PictureStrip)editor.Controls["pictures"];
                        if(action=="取消") {
                            editor.BeginInvoke(new Action(delegate {
                                var preview=Application.OpenForms[2]; ButtonFor(preview,"＋").PerformClick();
                                Capture(preview,"preview-picture-zoom"); ButtonFor(preview,"关闭").PerformClick();
                            }));
                            ((Button)strip.Controls[0]).PerformClick(); strip.Add(first);
                        }
                        ((Button)strip.Controls[0].Controls[0]).PerformClick();
                        ButtonFor(editor,action).PerformClick();
                    }));
                    MouseForRow(list,0,16);
                    Assert(s.Pictures(note.Id).Count==(action=="取消" ? 2:1));
                    Assert(Convert.ToBase64String(s.Original(s.Pictures(note.Id)[0].Id))==Convert.ToBase64String(action=="取消" ? first.Data:second.Data));
                }
                s.Delete(note); Assert(s.Pictures(note.Id).Count==0 && s.Pictures(task.Id).Count==2);
            }
            s.Delete(task); Assert(s.Pictures(task.Id).Count==0);
            s.Run("BEGIN");
            for(int i=0;i<1000;i++) s.Save(null,day,false,"进度"+i,new[]{first},new string[0]);
            var timer=Stopwatch.StartNew(); var rows=s.DailyTasks(Store.Today); timer.Stop();
            Assert(rows.Count==1000 && rows.TrueForAll(row=>row.Pictures==1));
            Console.WriteLine("1k tasks with picture counts ms="+timer.Elapsed.TotalMilliseconds);
            s.Run("ROLLBACK");
        }
        Console.WriteLine("Picture drafts, preview, persistence, carry, search, rollback and removal passed");
    }
    [STAThread] static void Main()
    {
        Control.CheckForIllegalCrossThreadCalls=true;
        Application.EnableVisualStyles();
        CheckUpdates();
        string path=Path.GetTempFileName(), day=DateTime.Today.ToString("yyyy-MM-dd");
        string dir=Directory.CreateDirectory(path+"-settings").FullName;
        try {
            CheckPictures(path,dir);
            using(var s=new Store(path)) {
                Assert(s.HistoryDays().Count==0);
                using(var empty=new Memo(s,dir,dir)) {
                    empty.ShowInTaskbar=false; empty.StartPosition=FormStartPosition.Manual; empty.Location=new Point(-4000,0); empty.Show();
                    s.Run("BEGIN");
                    string longTask="整理客服渠道、权限和姓名，核对每个账号的工号及所属部门，生成每日更新表格。";
                    CreateEntry(empty,"添加任务",longTask,"preview-task-input");
                    foreach(Control control in empty.Controls) if(control is ListBox) {
                        var list=(ListBox)control;
                        Assert(list.GetItemHeight(0)>54);
                        CheckScrollEdge(list,1);
                        Capture(empty,"preview-wrap");
                        empty.Width=860; list.Update(); Assert(list.GetItemHeight(0)==54); empty.Width=464; list.Update();
                        var original=list.Items[0];
                        RightClick(list,20);
                        if(original!=list.Items[0]) throw new Exception("Toggle rebuilt the task list");
                        Assert(empty.Controls.ContainsKey("progress") && empty.Controls["progress"].Text.Contains("全部完成"));
                        Capture(empty,"preview-complete");
                        RightClick(list,45); Assert(empty.Controls["progress"].Text.Contains("0 / 1"));
                        string lines="整理客户资料\r\n核对渠道和权限\r\n发送给负责人";
                        CreateEntry(empty,"添加任务",lines,"preview-task-lines");
                        Assert(((Entry)list.Items[0]).Body==lines && list.GetItemHeight(0)>74);
                        ButtonFor(empty,"备忘").PerformClick();
                        CreateEntry(empty,"写备忘",longTask+"\r\n整理后通知负责人。","preview-note-input");
                        Assert(list.GetItemHeight(0)>74); Capture(empty,"preview-wrap-note");
                        CreateEntry(empty,"写备忘",new string('测',500),"preview-long-note",true);
                        Assert(list.GetItemHeight(0)>255);
                        empty.BeginInvoke(new Action(delegate {
                            var editor=Application.OpenForms[1];
                            var text=(TextBox)editor.ActiveControl;
                            Assert(text.TextLength==500 && !text.Parent.Controls["scrollThumb"].Visible);
                            ButtonFor(editor,"取消").PerformClick();
                        }));
                        MouseForRow(list,0,16);
                        for(int i=0;i<30;i++) s.Add(day,true,new string('测',100)+i);
                        ButtonFor(empty,"备忘").PerformClick();
                        CheckScrollThumb(empty,list);
                        var below=(Entry)list.Items[20];
                        Assert(below.MeasuredWidth==0);
                        list.TopIndex=20; list.Update();
                        Assert(below.MeasuredWidth>0 && list.GetItemHeight(20)>54);
                        empty.Width=860; list.Update();
                        int wide=list.GetItemHeight(20);
                        empty.Width=464; list.Update();
                        Assert(list.GetItemHeight(20)>wide);
                        list.TopIndex=0; list.Update(); Assert(list.GetItemHeight(0)>54);
                    }
                    s.Run("ROLLBACK");
                    empty.AdvanceDate(DateTime.Today.AddDays(1)); CheckHeading(empty,DateTime.Today.AddDays(1));
                    empty.AdvanceDate(DateTime.Today);
                    ButtonFor(empty,"历史").PerformClick(); CheckHeading(empty,DateTime.Today);
                    Assert(!empty.Controls["year"].Visible && !empty.Controls["day"].Visible);
                }
                s.Add(day,false,"核对本周的项目进度"); s.Add(day,false,"整理会议纪要，发给同事"); s.Add(day,false,"预约周五的会议室");
                s.Toggle(s.Read(0,day,"",0)[1]);
                s.Add("2020-01-02",true,"电话\r\nTest ' %_ 中文");
                s.Add("2020-01-02",false,"确认下周的交付安排");
            }
            using(var s=new Store(path)) {
                Assert(s.Read(0,day,"",0).Count==4 && s.Read(0,day,"",0)[1].Done);
                Assert(s.Read(2,day,"",0).Count==2 && s.Read(3,"2020-01-02","",0).Count==2);
                var note=s.Read(4,day,"test ' %_ 中",0)[0]; Assert(note.Note); s.Edit(note,"更新"); Assert(s.Read(1,day,"",0)[0].Body=="更新");
                s.Delete(note); Assert(s.Read(4,day,"更新",0).Count==0);
                var old=s.Read(0,day,"",0)[3];
                string tomorrow=DateTime.Today.AddDays(1).ToString("yyyy-MM-dd");
                Assert(s.DailyTasks(tomorrow).Count==3);
                s.Toggle(old); Assert(s.DailyTasks(day)[3].Done && s.DailyTasks(tomorrow).Count==2);
                s.Toggle(old); Assert(s.DailyTasks(tomorrow).Count==3 && s.Read(4,day,"交付安排",0).Count==1);
                s.Add(tomorrow,false,"明天的任务");
                s.Add(DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"),false,"跟进客户反馈");
                s.Add(DateTime.Today.AddDays(-2).ToString("yyyy-MM-dd"),false,"补充测试记录");
                Assert(s.Read(0,day,"",0).Count==6 && s.Read(0,tomorrow,"",0).Count==1);
                Assert(Memo.DividerText("2025-12-31",new DateTime(2026,1,1))=="昨天遗留");
                Assert(Memo.DividerText("2025-12-30",new DateTime(2026,1,1))=="前天遗留");
                using(var f=new Memo(s,dir,dir)) {
                    f.ShowInTaskbar=false; f.StartPosition=FormStartPosition.Manual; f.Location=new Point(-4000,0); f.Show(); Application.DoEvents();
                    CheckPinnedTabs(f);
                    foreach(int w in new[]{464,600,452}) {
                        f.ClientSize=new Size(w,616); Application.DoEvents();
                        var tasks=ButtonFor(f,"任务清单"); var notes=ButtonFor(f,"备忘"); var history=ButtonFor(f,"历史");
                        Assert(tasks.Size==notes.Size && notes.Size==history.Size && tasks.Right<=notes.Left && notes.Right<=history.Left);
                        Capture(f,"preview"+w);
                    }
                    var field=(TextBox)f.Controls.Find("entry",true)[0];
                    Assert(!field.Visible);
                    ListBox list=null;
                    foreach(Control c in f.Controls) if(c is ListBox) list=(ListBox)c;
                    f.ClientSize=new Size(464,800);
                    int bottom=list.GetItemRectangle(3).Bottom;
                    CheckHover(list,3,bottom-27,true);
                    Capture(f,"preview-hover");
                    CheckHover(list,3,-1,false);
                    CheckHover(list,3,bottom-1,true);
                    CheckHover(list,3,bottom-55,false);
                    CheckRowClicks(list);
                    f.ClientSize=new Size(452,616);
                    f.AdvanceDate(DateTime.Today.AddDays(1));
                    Assert(!f.Controls["next"].Enabled);
                    Assert(((Entry)list.Items[0]).Day==tomorrow && list.Items.Count==6 && !field.Visible);
                    Assert(((Entry)list.Items[1]).Divider=="昨天遗留");
                    f.AdvanceDate(DateTime.Today.AddDays(2));
                    Assert(list.Items.Count==6 && ((Entry)list.Items[0]).Divider=="昨天遗留");
                    f.AdvanceDate(DateTime.Today);
                    Assert(list.GetItemHeight(3)==82 && list.GetItemHeight(0)==54);
                    int taskY=list.GetItemRectangle(3).Bottom-27;
                    RightClick(list,taskY-35); Assert(!s.DailyTasks(day)[3].Done);
                    RightClick(list,taskY,list.GetItemRectangle(2).Bottom-27);
                    Assert(!s.DailyTasks(day)[3].Done && !s.DailyTasks(day)[2].Done);
                    RightClick(list,taskY); Assert(s.DailyTasks(day)[3].Done);
                    RightClick(list,taskY); Assert(!s.DailyTasks(day)[3].Done);
                    MouseForRow(list,3,10); Assert(!s.DailyTasks(day)[3].Done);
                    MouseForRow(list,3,52); Assert(s.DailyTasks(day)[3].Done);
                    MouseForRow(list,3,52); Assert(!s.DailyTasks(day)[3].Done);
                    CheckCancelledHold(list,true);
                    Drag(list,0,0); Assert(!s.DailyTasks(day)[0].Done);
                    Drag(list,0,2,false); Assert(s.DailyTasks(day)[0].Body.StartsWith("预约"));
                    Drag(list,0,2); Assert(s.DailyTasks(day)[2].Body.StartsWith("预约"));
                    Drag(list,2,3); Assert(s.DailyTasks(day)[2].Body.StartsWith("预约"));
                    Drag(list,2,0); Assert(s.DailyTasks(day)[0].Body.StartsWith("预约"));
                    Drag(list,0,1); Assert(s.DailyTasks(day)[1].Body.StartsWith("预约"));
                    var next=(Button)f.Controls["next"];
                    Assert(!next.Enabled); next.PerformClick();
                    Assert(((Entry)list.Items[0]).Day==day);
                    ((Button)f.Controls["prev"]).PerformClick(); Assert(next.Enabled);
                    foreach(string tab in new[]{"备忘","历史","任务清单"}) {
                        ButtonFor(f,tab).PerformClick(); CheckHeading(f,DateTime.Today.AddDays(-1),false);
                        Assert(next.Visible==(tab=="任务清单"));
                    }
                    CreateEntry(f,"添加任务","昨日检查","preview-yesterday");
                    var added=s.Read(0,DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"),"",0)[0];
                    Assert(added.Body=="昨日检查"); s.Delete(added);
                    next.PerformClick(); Assert(!next.Enabled && ((Entry)list.Items[0]).Day==day);
                    s.Add(tomorrow,false,"已有的明日记录");
                    CreateEntry(f,"添加任务","新增任务","preview-new-task");
                    Assert(s.Read(0,day,"",0).Count==7);
                    foreach(Control c in f.Controls) if(c is Button && c.AccessibleName=="搜索全部记录") ((Button)c).PerformClick();
                    Assert(field.Visible && field.Focused && field.ImeMode!=ImeMode.Disable);
                    foreach(string name in new[]{"任务清单","备忘","历史"}) Assert(!ButtonFor(f,name).Visible);
                    Assert(field.Parent.Top==ButtonFor(f,"任务清单").Top && ButtonFor(f,"搜索").Top==field.Parent.Top);
                    Capture(f,"preview-search-idle");
                    Assert(!list.Visible && list.Items.Count==0);
                    field.Text="   "; ButtonFor(f,"搜索").PerformClick();
                    Assert(!list.Visible && list.Items.Count==0 && field.Focused);
                    field.Text="任务"; ButtonFor(f,"搜索").PerformClick();
                    field.Clear(); Application.DoEvents();
                    Assert(!list.Visible && list.Items.Count==0);
                    field.Text="交付"; ButtonFor(f,"搜索").PerformClick();
                    field.Text="新增";
                    ButtonFor(f,"搜索").PerformClick();
                    WaitUntil(()=>list.Visible);
                    Assert(list.Visible && list.Items.Count==1 && ((Entry)list.Items[0]).Body=="新增任务");
                    CheckCancelledHold(list,false);
                    RightClick(list,27); Assert(s.Read(4,day,"新增任务",0)[0].Done);
                    RightClick(list,27); Assert(!((Entry)list.Items[0]).Done);
                    Capture(f,"preview-search");
                    CheckRowClicks(list);
                    field.Clear();
                    Assert(!list.Visible && list.Items.Count==0);
                    field.Text="新增"; ButtonFor(f,"搜索").PerformClick();
                    ((Button)f.Controls["search"]).PerformClick(); Application.DoEvents();
                    Assert(list.Items.Count==7);
                    foreach(string name in new[]{"任务清单","备忘","历史"}) Assert(ButtonFor(f,name).Visible);
                    Assert(!field.Visible && ButtonFor(f,"任务清单").BackColor==Ui.Leaf);
                    ButtonFor(f,"历史").PerformClick();
                    RightClick(list,27); Assert(((Entry)list.Items[0]).Id=="");
                    foreach(int w in new[]{600,464,452}) {
                        f.ClientSize=new Size(w,616); Application.DoEvents();
                        Assert(f.Controls["year"].Left>ButtonFor(f,"历史").Right && f.Controls["day"].Right==w-22);
                        Capture(f,"history"+w);
                    }
                    CheckCancelledHold(list,false);
                    int days=list.Items.Count;
                    MouseForRow(list,0,27);
                    Assert(((Entry)list.Items[0]).Id=="" && ((Entry)list.Items[1]).Day==tomorrow && list.Items.Count==days+2);
                    RightClick(list,81); Assert(s.Read(0,tomorrow,"",0)[0].Done);
                    RightClick(list,81); Assert(!s.Read(0,tomorrow,"",0)[0].Done);
                    MouseForRow(list,0,27); Assert(list.Items.Count==days);
                    Assert(f.Controls["day"].Text==DateTime.Today.AddDays(1).Day.ToString());
                    PickHistory(f,DateTime.Today.AddDays(-2));
                    Assert(((Entry)list.SelectedItem).Day==DateTime.Today.AddDays(-2).ToString("yyyy-MM-dd"));
                    PickHistory(f,DateTime.Today);
                    Assert(((Entry)list.SelectedItem).Day==day && list.Items.Count==days+4);
                    Capture(f,"preview-history-open");
                    ButtonFor(f,"备忘").PerformClick(); Assert(!f.Controls["year"].Visible);
                    foreach(Control c in f.Controls) if(c is ListBox) Assert(!c.Visible);
                    Capture(f,"preview-empty");
                    Assert(!field.Visible);
                    CreateEntry(f,"写备忘","周五复盘：整理本周进度，列出下周优先事项。","preview-editor");
                    Assert(s.Read(1,day,"",0).Count==1);
                    CheckRowClicks(list,14);
                    Assert(!((Entry)list.Items[0]).Starred);
                    foreach(Control c in f.Controls) if(c is ListBox) Assert(c.Visible);
                    s.Add(day,true,"整理好的资料放在共享目录");
                    s.Add(day,true,"每周一上午十点例会");
                    ButtonFor(f,"备忘").PerformClick();
                    RightClick(list,list.GetItemRectangle(2).Bottom+20);
                    Assert(!((Entry)list.Items[0]).Starred);
                    RightClick(list,list.GetItemRectangle(2).Bottom-27);
                    Assert(((Entry)list.Items[0]).Starred && ((Entry)list.Items[0]).Body.StartsWith("周五"));
                    RightClick(list,27); Assert(!s.Read(1,day,"",0).Exists(e=>e.Starred));
                    Console.WriteLine("Right-click task, search, star, undo and invalid targets passed");
                    RightClick(list,list.GetItemRectangle(2).Bottom-27);
                    Assert(((Entry)list.Items[0]).Starred && ((Entry)list.Items[0]).Body.StartsWith("周五"));
                    Drag(list,0,1); Assert(((Entry)list.Items[0]).Starred);
                    Drag(list,2,1,true,14); Assert(((Entry)list.Items[1]).Body.StartsWith("整理"));
                    CheckHover(list,1,list.GetItemRectangle(1).Bottom-27,true);
                    Capture(f,"preview-notes");
                    CheckHover(list,1,list.GetItemRectangle(2).Bottom+1,false);
                    CheckRowClicks(list,14);
                    RightClick(list,27); Assert(!((Entry)list.Items[2]).Starred);
                    RightClick(list,list.GetItemRectangle(2).Bottom-27);
                    Assert(!s.Read(2,day,"",0).Exists(e=>e.Done));
                    ButtonFor(f,"历史").PerformClick();
                    MouseForRow(list,1,27);
                    Assert(((Entry)list.Items[1]).Body=="任务 1 / 4     备忘 3");
                    RightClick(list,list.GetItemRectangle(2).Bottom-27);
                    Assert(((Entry)list.Items[1]).Body=="任务 2 / 4     备忘 3");
                    RightClick(list,list.GetItemRectangle(2).Bottom-27);
                    Assert(((Entry)list.Items[6]).Starred);
                    RightClick(list,list.GetItemRectangle(6).Bottom-27);
                    Assert(!((Entry)list.Items[6]).Starred);
                    list.TopIndex=1;
                    RightClick(list,list.GetItemRectangle(8).Bottom-27);
                    Assert(((Entry)list.Items[6]).Starred && ((Entry)list.Items[6]).Body.StartsWith("周五"));
                    Capture(f,"preview-history-mixed");
                    ButtonFor(f,"备忘").PerformClick();
                    f.BeginInvoke(new Action(delegate {
                        var prompt=Application.OpenForms[1];
                        Capture(prompt,"preview-confirm");
                        Assert(prompt.AcceptButton==prompt.CancelButton);
                        ButtonFor(prompt,"取消").PerformClick();
                    }));
                    Assert(!Ui.Prompt(f,"删除这条备忘？","删除后无法恢复。",true));
                    CheckWindow(f,field);
                }
                using(var restored=new Memo(s,dir,dir)) {
                    var menu=restored.tray.ContextMenuStrip.Items;
                    Assert(restored.TopMost && ((ToolStripMenuItem)menu["pin"]).Checked);
                    Assert(((ToolStripMenuItem)menu["startup"]).Checked);
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                    dynamic link=shell.CreateShortcut(Directory.GetFiles(dir,"*.lnk")[0]);
                    Assert(String.Equals((string)link.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase));
                    menu["startup"].PerformClick(); menu["pin"].PerformClick();
                    var behavior=(ToolStripMenuItem)menu["closeAction"];
                    Assert(((ToolStripMenuItem)behavior.DropDownItems[1]).Checked);
                    behavior.DropDownItems[0].PerformClick();
                    Assert(((ToolStripMenuItem)behavior.DropDownItems[0]).Checked);
                }
                using(var restored=new Memo(s,dir,dir)) {
                    restored.Opacity=0; restored.Show(); Assert(!restored.TopMost);
                    ((Button)restored.Controls["close"]).PerformClick(); Assert(restored.IsDisposed);
                }
                File.Delete(Path.Combine(dir,"close-action"));
                Console.WriteLine("Drag sorting, close choice and tray override passed");
                Console.WriteLine("Pin persistence and isolated startup shortcut passed");
                s.Run("BEGIN"); for(int i=0;i<10000;i++) s.Add("2020-01-02",false,"示例任务"+i); s.Run("COMMIT");
                var t=Stopwatch.StartNew(); Assert(s.Read(4,day,"不存在",0).Count==0); Console.WriteLine("10k miss ms="+t.Elapsed.TotalMilliseconds);
                Assert(s.Read(4,day,"示例",1).Count==81);
                s.Run("BEGIN");
                for(int i=0;i<85;i++) s.Add(new DateTime(2022,1,1).AddDays(i*2).ToString("yyyy-MM-dd"),true,"历史测试");
                s.Add("2023-03-07",true,"跨月测试");
                s.Add("2023-09-05",false,"断档测试");
                s.Add("2023-09-14",true,"跨月测试");
                s.Add("2023-09-21",true,"跨月测试");
                var dates=s.HistoryDays();
                Assert(dates.Count==94 && dates[0]==DateTime.Today.AddDays(1));
                Assert(!dates.Contains(new DateTime(2022,1,2)) && dates.IndexOf(new DateTime(2022,1,3))>=Store.PageSize);
                using(var f=new Memo(s,dir,dir)) {
                    f.ShowInTaskbar=false; f.StartPosition=FormStartPosition.Manual; f.Location=new Point(-4000,0); f.Show();
                    ButtonFor(f,"历史").PerformClick();
                    PickHistory(f,new DateTime(2022,1,3));
                    foreach(Control c in f.Controls) if(c is ListBox) {
                        var list=(ListBox)c;
                        Assert(((Entry)list.SelectedItem).Day=="2022-01-03" && ButtonFor(f,"上一页").Visible);
                        Assert(((Entry)list.Items[list.SelectedIndex+1]).Body=="历史测试");
                        CheckSparseDates(f,list);
                    }
                }
                s.Run("ROLLBACK");
                Console.WriteLine("History expansion, recorded dates and cross-page location passed");
            }
            using(var reopened=new Store(path)) {
                var notes=reopened.Read(1,day,"",0);
                Assert(notes[0].Starred && notes[1].Body.StartsWith("整理"));
                Assert(reopened.Read(3,day,"",0)[2].Body.StartsWith("预约"));
            }
            Console.WriteLine("Stars, dividers, carry and completion checks passed");
        } finally { File.Delete(path); if(Directory.GetFiles(dir).Length==0) Directory.Delete(dir); }
        Console.WriteLine("PASS");
    }
}
