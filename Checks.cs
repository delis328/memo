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
    static Button ButtonFor(Form f,string caption)
    {
        foreach(Control c in f.Controls) if(c is Button && c.Text==caption) return (Button)c;
        throw new Exception("Missing button: "+caption);
    }
    static void Mouse(Form f,string action,int x,int y)
    {
        typeof(Control).GetMethod("OnMouse"+action,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
            .Invoke(f,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,y,0)});
    }
    static void MouseForRow(ListBox list,int index,int offset)
    {
        typeof(Control).GetMethod("OnMouseClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
            .Invoke(list,new object[]{new MouseEventArgs(MouseButtons.Left,1,14,list.GetItemRectangle(index).Top+offset,0)});
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr buttons,IntPtr point);
    static void Drag(ListBox list,int from,int to)
    {
        int x=list.ClientSize.Width-16;
        int y=list.GetItemRectangle(to).Bottom-27;
        foreach(int msg in new[]{0x201,0x200,0x202}) {
            int rowY=msg==0x201 ? list.GetItemRectangle(from).Bottom-27:y;
            SendMessage(list.Handle,msg,new IntPtr(msg==0x202 ? 0:1),new IntPtr((rowY<<16)|x));
        }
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
        field.Text="未提交的草稿";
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
        int expected=Math.Min(badge.Top,work.Bottom-f.Height);
        Mouse(badge,"Down",20,20); Mouse(badge,"Up",20,20);
        Assert(f.Top==expected);
        Assert(!badge.Visible && f.Visible && work.Contains(f.Bounds) && field.Text=="未提交的草稿");
        foreach(Control c in f.Controls) if(c.AccessibleName=="最小化到托盘") ((Button)c).PerformClick();
        Assert(!f.Visible); f.RestoreSheet(); Assert(f.Visible);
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
        f.Hide(); f.tray.ContextMenuStrip.Items[0].PerformClick(); Assert(f.Visible);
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
    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        CheckUpdates();
        string path=Path.GetTempFileName(), day=DateTime.Today.ToString("yyyy-MM-dd");
        string dir=Directory.CreateDirectory(path+"-settings").FullName;
        try {
            using(var s=new Store(path)) {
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
                    foreach(int w in new[]{464,600,452}) {
                        f.ClientSize=new Size(w,616); Application.DoEvents();
                        Capture(f,"preview"+w);
                    }
                    var field=(TextBox)f.Controls.Find("entry",true)[0];
                    ListBox list=null;
                    foreach(Control c in f.Controls) if(c is ListBox) list=(ListBox)c;
                    field.Text="跨日草稿";
                    f.AdvanceDate(DateTime.Today.AddDays(1));
                    Assert(((Entry)list.Items[0]).Day==tomorrow && list.Items.Count==6 && field.Text=="跨日草稿");
                    Assert(((Entry)list.Items[1]).Divider=="昨天遗留");
                    f.AdvanceDate(DateTime.Today.AddDays(2));
                    Assert(list.Items.Count==6 && ((Entry)list.Items[0]).Divider=="昨天遗留");
                    f.AdvanceDate(DateTime.Today);
                    Assert(list.GetItemHeight(3)==82 && list.GetItemHeight(0)==54);
                    MouseForRow(list,3,10); Assert(!s.DailyTasks(day)[3].Done);
                    MouseForRow(list,3,52); Assert(s.DailyTasks(day)[3].Done);
                    MouseForRow(list,3,52); Assert(!s.DailyTasks(day)[3].Done);
                    Drag(list,0,2); Assert(s.DailyTasks(day)[2].Body.StartsWith("预约"));
                    Drag(list,2,3); Assert(s.DailyTasks(day)[2].Body.StartsWith("预约"));
                    Drag(list,2,0); Assert(s.DailyTasks(day)[0].Body.StartsWith("预约"));
                    Drag(list,0,1); Assert(s.DailyTasks(day)[1].Body.StartsWith("预约"));
                    field.Text="新增任务";
                    foreach(Control c in f.Controls) if(c is Button && c.Text=="添加") ((Button)c).PerformClick();
                    Assert(s.Read(0,day,"",0).Count==7);
                    foreach(Control c in f.Controls) if(c is Button && c.AccessibleName=="搜索全部记录") ((Button)c).PerformClick();
                    field.Text="新增";
                    foreach(Control c in f.Controls) if(c is Button && c.Text=="搜索") ((Button)c).PerformClick();
                    foreach(Control c in f.Controls) if(c is ListBox) Assert(((ListBox)c).Items.Count==1);
                    Capture(f,"preview-search");
                    ButtonFor(f,"历史").PerformClick();
                    Capture(f,"history");
                    ButtonFor(f,"备忘").PerformClick();
                    foreach(Control c in f.Controls) if(c is ListBox) Assert(!c.Visible);
                    Capture(f,"preview-empty");
                    field.Text="周五复盘：整理本周进度，列出下周优先事项。";
                    f.BeginInvoke(new Action(delegate {
                        var editor=Application.OpenForms[1];
                        editor.BeginInvoke(new Action(delegate {
                            Capture(editor,"preview-editor");
                            ButtonFor(editor,"保存").PerformClick();
                        }));
                    }));
                    ButtonFor(f,"写备忘").PerformClick();
                    Assert(s.Read(1,day,"",0).Count==1);
                    foreach(Control c in f.Controls) if(c is ListBox) Assert(c.Visible);
                    s.Add(day,true,"整理好的资料放在共享目录");
                    s.Add(day,true,"每周一上午十点例会");
                    ButtonFor(f,"备忘").PerformClick();
                    MouseForRow(list,2,27);
                    Assert(((Entry)list.Items[0]).Starred && ((Entry)list.Items[0]).Body.StartsWith("周五"));
                    Drag(list,0,1); Assert(((Entry)list.Items[0]).Starred);
                    Drag(list,2,1); Assert(((Entry)list.Items[1]).Body.StartsWith("整理"));
                    Capture(f,"preview-notes");
                    MouseForRow(list,0,27); Assert(!((Entry)list.Items[2]).Starred);
                    MouseForRow(list,2,27);
                    Assert(!s.Read(2,day,"",0).Exists(e=>e.Done));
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
