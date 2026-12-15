using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

static class Installer
{
    internal static readonly string DataDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DailyMemo");
    const string Gate=@"Local\DailyMemo_Installing_B41A4";
    static string Signal(string id) { return @"Local\DailyMemo_Ready_"+id; }
    internal static void Cleanup(string path)
    {
        try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    static Process Start(string program,string args)
    {
        return Process.Start(new ProcessStartInfo(program,args) { UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(program) });
    }
    internal static void Launch(string staging,Updates.Release release)
    {
        string id=staging.Substring(staging.Length-32);
        using(var started=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(id))) {
            File.Copy(Application.ExecutablePath,staging+".exe");
            try {
                using(var helper=Start(staging+".exe","--apply "+Process.GetCurrentProcess().Id+" "+id+" "+release.tag_name+" "+release.File.digest.Substring(7)+" "+release.File.size)) {
                    if(!started.WaitOne(6000)) throw new IOException("更新助手未就绪，请稍后重试。");
                }
            } catch { Cleanup(staging+".exe"); throw; }
        }
    }
    internal static bool Installing()
    {
        EventWaitHandle gate;
        if(!EventWaitHandle.TryOpenExisting(Gate,out gate)) return false;
        gate.Dispose(); return true;
    }
    internal static void Ready(string id,bool updated)
    {
        if(updated) {
            EventWaitHandle ready;
            if(!EventWaitHandle.TryOpenExisting(Signal(id),out ready)) return;
            using(ready) ready.Set();
        }
        string helper=Application.ExecutablePath+"."+id+".exe";
        Task.Run(delegate {
            for(int i=0;i<20 && File.Exists(helper);i++) { Thread.Sleep(500); Cleanup(helper); }
        });
    }
    internal static void Apply(string[] args)
    {
        Guid token;
        if(args.Length!=6 || !Guid.TryParseExact(args[2],"N",out token)) return;
        string id=args[2], db=Path.Combine(DataDir,"memo.db");
        bool first;
        using(var guard=new EventWaitHandle(false,EventResetMode.ManualReset,Gate,out first)) {
            if(!first) return;
            string exe,stage;
            try {
                using(var parent=Process.GetProcessById(int.Parse(args[1]))) {
                    exe=parent.MainModule.FileName; stage=exe+"."+id;
                    if(!String.Equals(Application.ExecutablePath,stage+".exe",StringComparison.OrdinalIgnoreCase) ||
                        Updates.Hash(exe)!=Updates.Hash(Application.ExecutablePath)) return;
                    using(var started=EventWaitHandle.OpenExisting(Signal(id))) started.Set();
                    if(!parent.WaitForExit(30000)) return;
                }
            } catch { return; }
            string backup=Path.Combine(DataDir,"backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+id.Substring(0,6));
            string saved=Path.Combine(backup,"memo.db");
            bool replaced=false;
            try {
                Updates.Verify(stage+".new",args[3],args[4],long.Parse(args[5]));
                if(File.Exists(db+"-wal") || File.Exists(db+"-journal")) throw new IOException("数据库尚未关闭，停止升级。");
                Directory.CreateDirectory(backup);
                File.Copy(db,saved);
                File.Replace(stage+".new",exe,stage+".old"); replaced=true;
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(id)))
                using(var child=Start(exe,"--updated "+id)) {
                    for(int i=0;i<300;i++) {
                        if(ready.WaitOne(100)) { Cleanup(stage+".old"); return; }
                        if(child.HasExited) throw new IOException("新版未能正常启动。");
                    }
                    if(!child.HasExited) {
                        Ui.Prompt(null,"未能确认更新结果","新版仍在运行，未强制退出或覆盖数据。备份位置："+backup);
                        return;
                    }
                    throw new IOException("启动超时。");
                }
            } catch(Exception ex) {
                Cleanup(stage+".new");
                try {
                    if(replaced) {
                        File.Replace(stage+".old",exe,null);
                        File.Copy(saved,db,true);
                        foreach(string suffix in new[]{"-journal","-wal","-shm"}) File.Delete(db+suffix);
                    }
                    using(var old=Start(exe,"--restored "+id)) { }
                } catch(Exception recovery) {
                    Ui.Prompt(null,"请手动恢复日笺",ex.Message+"\r\n"+recovery.Message+"\r\n备份："+backup+"\r\n旧程序："+stage+".old");
                }
            }
        }
    }
}
