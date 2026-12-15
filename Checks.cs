using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
class Checks
{
    static void Assert(bool ok) { if(!ok) throw new Exception("check failed"); }
    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        string path=Path.GetTempFileName(), day=DateTime.Today.ToString("yyyy-MM-dd");
        try {
            using(var s=new Store(path)) {
                s.Add(day,false,"核对本周的项目进度"); s.Add(day,false,"整理会议纪要，发给同事"); s.Add(day,false,"预约周五的会议室");
                s.Toggle(s.Read(0,day,"",0)[1]);
                s.Add("2020-01-02",true,"电话\r\nTest ' %_ 中文");
                s.Add("2020-01-02",false,"old");
            }
            using(var s=new Store(path)) {
                Assert(s.Read(0,day,"",0).Count==3 && s.Read(0,day,"",0)[1].Done);
                Assert(s.Read(2,day,"",0).Count==2 && s.Read(3,"2020-01-02","",0).Count==2);
                var note=s.Read(4,day,"test ' %_ 中",0)[0]; Assert(note.Note); s.Edit(note,"更新"); Assert(s.Read(1,day,"",0)[0].Body=="更新");
                s.Delete(note); Assert(s.Read(4,day,"更新",0).Count==0);
                using(var f=new Memo(s)) {
                    f.ShowInTaskbar=false; f.StartPosition=FormStartPosition.Manual; f.Location=new Point(-4000,0); f.Show(); Application.DoEvents();
                    foreach(int w in new[]{464,600,452}) {
                        f.ClientSize=new Size(w,582); Application.DoEvents();
                        using(var b=new Bitmap(f.Width,f.Height)) { f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size)); b.Save("preview"+w+".png"); }
                    }
                    var field=(TextBox)f.Controls.Find("entry",true)[0];
                    field.Text="新增任务";
                    foreach(Control c in f.Controls) if(c is Button && c.Text=="添加") ((Button)c).PerformClick();
                    Assert(s.Read(0,day,"",0).Count==4);
                    foreach(Control c in f.Controls) if(c is Button && c.AccessibleName=="搜索全部记录") ((Button)c).PerformClick();
                    field.Text="新增";
                    foreach(Control c in f.Controls) if(c is Button && c.Text=="搜索") ((Button)c).PerformClick();
                    foreach(Control c in f.Controls) if(c is ListBox) Assert(((ListBox)c).Items.Count==1);
                    foreach(Control c in f.Controls) if(c is Button && c.Text=="历史") ((Button)c).PerformClick();
                    using(var b=new Bitmap(f.Width,f.Height)) { f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size)); b.Save("history.png"); }
                }
                s.Run("BEGIN"); for(int i=0;i<10000;i++) s.Add("2020-01-02",false,"示例任务"+i); s.Run("COMMIT");
                var t=Stopwatch.StartNew(); Assert(s.Read(4,day,"不存在",0).Count==0); Console.WriteLine("10k miss ms="+t.Elapsed.TotalMilliseconds);
                Assert(s.Read(4,day,"示例",1).Count==81);
            }
        } finally { File.Delete(path); }
        Console.WriteLine("PASS");
    }
}
