using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly:AssemblyVersion("0.3.1.0")]

static class Updates
{
    internal const string Releases="https://github.com/delis328/memo/releases/";
    const string Latest="https://api.github.com/repos/delis328/memo/releases/latest";
    internal static readonly Version Current=typeof(Updates).Assembly.GetName().Version;
    internal static string Label { get { return "v"+Current.ToString(3); } }
    internal class Asset {
        public string name {get;set;}
        public string digest {get;set;}
        public string state {get;set;}
        public long size {get;set;}
        public string browser_download_url {get;set;}
    }
    internal class Release {
        public string tag_name {get;set;}
        public string body {get;set;}
        public bool? draft {get;set;}
        public bool? prerelease {get;set;}
        public Asset[] assets {get;set;}
        [ScriptIgnore] public Asset File;
    }
    static bool IsNewer(string tag)
    {
        Version version;
        if(!Regex.IsMatch(tag??"",@"^v[0-9]+\.[0-9]+\.[0-9]+\z") || !Version.TryParse(tag.Substring(1)+".0",out version))
            throw new InvalidDataException("无法识别正式版信息。");
        return version>Current;
    }
    internal static Release Parse(string json)
    {
        var r=new JavaScriptSerializer().Deserialize<Release>(json);
        if(r==null || r.draft!=false || r.prerelease!=false) throw new InvalidDataException("无法识别正式版信息。");
        if(!IsNewer(r.tag_name)) return null;
        r.File=null;
        foreach(var a in r.assets??new Asset[0]) {
            if(a.name!="Memo.exe" && a.name!="Memo-"+r.tag_name+"-win-x64.exe") continue;
            if(r.File!=null || a.state!="uploaded" || a.size<=0 || a.size>32*1024*1024 ||
                a.browser_download_url!=Releases+"download/"+r.tag_name+"/"+a.name ||
                !Regex.IsMatch(a.digest??"",@"^sha256:[a-fA-F0-9]{64}\z")) throw new InvalidDataException("更新附件或校验信息不符合要求。");
            r.File=a;
        }
        if(r.File==null) throw new InvalidDataException("未找到 Windows x64 正式版附件。");
        return r;
    }
    internal static string Hash(string path)
    {
        using(var stream=File.OpenRead(path)) using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    internal static void Verify(string path,string tag,string hash,long size)
    {
        if(new FileInfo(path).Length!=size || !String.Equals(Hash(path),hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("文件大小或 SHA-256 不匹配，已停止更新。");
        var app=AssemblyName.GetAssemblyName(path);
        if(app.Name!="Memo" || app.ProcessorArchitecture!=ProcessorArchitecture.Amd64 || app.Version<=Current ||
            "v"+app.Version.ToString(3)!=tag || app.Version.Revision!=0) throw new InvalidDataException("程序版本或架构不匹配。");
    }
    static HttpClient Client()
    {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false,UseCookies=false });
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DailyMemo/"+Current.ToString(3));
        client.MaxResponseContentBufferSize=1024*1024;
        return client;
    }
    internal static async Task<Release> Check(CancellationToken token)
    {
        using(var client=Client()) return await Check(client,token);
    }
    internal static async Task<Release> Check(HttpClient client,CancellationToken token)
    {
        using(var response=await client.GetAsync(Latest,token)) {
            int code=(int)response.StatusCode;
            if(code==403 || code==429) {
                // 发布页只用于判断版本，不用未经校验的附件自动安装。
                using(var page=await client.GetAsync(Releases+"latest",HttpCompletionOption.ResponseHeadersRead,token)) {
                    const string prefix=Releases+"tag/";
                    var location=page.Headers.Location;
                    if((int)page.StatusCode!=302 || location==null || !location.OriginalString.StartsWith(prefix,StringComparison.Ordinal))
                        throw new InvalidDataException("暂时无法确认最新版本，请稍后重试或前往发布页查看。");
                    string tag=location.OriginalString.Substring(prefix.Length);
                    return IsNewer(tag) ? new Release { tag_name=tag }:null;
                }
            }
            response.EnsureSuccessStatusCode();
            return Parse(await response.Content.ReadAsStringAsync());
        }
    }
    internal static async Task Download(Release release,string path,IProgress<int> progress,CancellationToken token)
    {
        var asset=release.File;
        using(var client=Client()) {
            var url=new Uri(asset.browser_download_url);
            using(var redirect=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token)) {
                url=redirect.Headers.Location;
                if((int)redirect.StatusCode!=302 || url==null || !url.IsAbsoluteUri || url.Scheme!="https" || !url.IsDefaultPort ||
                    url.Host!="release-assets.githubusercontent.com") throw new IOException("GitHub 下载地址异常，请手动下载。");
            }
            using(var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token)) {
                response.EnsureSuccessStatusCode();
                using(var src=await response.Content.ReadAsStreamAsync())
                using(token.Register(src.Dispose))
                using(var dest=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    var buffer=new byte[32768]; int n;
                    while((n=await src.ReadAsync(buffer,0,buffer.Length,token))!=0) {
                        if(dest.Length+n>asset.size) throw new InvalidDataException("附件超过声明大小。");
                        dest.Write(buffer,0,n); progress.Report((int)(dest.Length*100/asset.size));
                    }
                }
            }
        }
        Verify(path,release.tag_name,asset.digest.Substring(7),asset.size);
    }
}

partial class Memo
{
    bool checking;
    void CheckUpdates()
    {
        if(checking || !Enabled) return;
        checking=true;
        RestoreSheet();
        try {
            using(var dialog=Ui.Dialog("检查更新",334)) {
                var status=new Label { Left=24, Top=58, Width=376, Height=26, Text="正在查询 GitHub Releases…" };
                var notes=new TextBox { Left=24,Top=90,Width=376,Height=158,Multiline=true,ReadOnly=true,TabStop=false,
                    BorderStyle=BorderStyle.None,BackColor=Color.White,ForeColor=Ui.Muted,ScrollBars=ScrollBars.Vertical };
                var progress=new ProgressBar { Left=24,Top=258,Width=376,Height=5,Style=ProgressBarStyle.Marquee };
                var cancel=Ui.ActionButton("取消",168,278,98); cancel.DialogResult=DialogResult.Cancel;
                var action=Ui.ActionButton("立即更新",274,278,126,true); action.Enabled=false;
                dialog.Controls.AddRange(new Control[]{status,notes,progress,cancel,action}); dialog.CancelButton=cancel;
                Updates.Release release=null;
                bool busy=false,manual=false,install=false,cancelled=false;
                CancellationTokenSource request=null;
                dialog.FormClosing+=delegate(object s,FormClosingEventArgs e) {
                    if(busy && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; cancelled=true; request.Cancel(); }
                };
                EventHandler run=async delegate {
                    if(busy) return;
                    if(manual) {
                        try { Process.Start(Updates.Releases+"latest"); } catch(Exception ex) { notes.Text=ex.Message; }
                        return;
                    }
                    busy=true; action.Enabled=false; progress.Visible=true; cancel.Text="取消";
                    string staging=null;
                    using(request=new CancellationTokenSource(TimeSpan.FromSeconds(release==null ? 18:90))) {
                        try {
                            if(release==null) {
                                release=await Updates.Check(request.Token);
                                if(release==null) {
                                    status.Text="当前已是最新正式版  ·  "+Updates.Label; notes.Text="无需更新。";
                                    notes.ScrollBars=ScrollBars.None; action.Visible=false; cancel.Left=302; cancel.Text="知道了";
                                } else if(release.File==null) {
                                    status.Text="发现新版本  ·  "+release.tag_name;
                                    notes.Text="暂时无法获取附件校验信息。可前往发布页手动下载，或稍后再试自动更新。";
                                    manual=true; action.Text="手动下载"; cancel.Text="关闭";
                                } else {
                                    status.Text=Updates.Label+"   →   "+release.tag_name+"     "+(release.File.size/1024.0).ToString("0.#")+" KB";
                                    string body=(release.body??"").Replace("\r\n","\n");
                                    notes.Text=Regex.Replace(body,@"(?m)^#{1,6} +|\*\*|`","").Replace("\n","\r\n");
                                    cancel.Text="稍后再说";
                                }
                            } else if(input.TextLength!=0 || (searching && draft.Length!=0)) {
                                status.Text="请先处理输入框里的内容"; notes.Text="为避免重启时丢失草稿，请先保存或清空输入，再检查更新。";
                                action.Visible=false; cancel.Left=302; cancel.Text="返回";
                            } else {
                                progress.Style=ProgressBarStyle.Continuous; status.Text="正在下载并校验 "+release.tag_name;
                                staging=Application.ExecutablePath+"."+Guid.NewGuid().ToString("N");
                                var percent=new Progress<int>(delegate(int value) { if(!dialog.IsDisposed) progress.Value=value; });
                                await Task.Run(()=>Updates.Download(release,staging+".new",percent,request.Token));
                                request.Token.ThrowIfCancellationRequested();
                                status.Text="正在准备备份，日笺将自动重启…";
                                cancel.Enabled=false; dialog.Refresh();
                                Installer.Launch(staging,release); install=true;
                            }
                        } catch(Exception ex) {
                            if(staging!=null) Installer.Cleanup(staging+".new");
                            status.Text=release==null ? "无法检查更新":"未安装更新";
                            notes.Text=(request.IsCancellationRequested ? "请求超时，请稍后重试。":ex.Message)+"\r\n当前程序未被替换。";
                            manual=true; cancel.Enabled=true; action.Text="手动下载"; cancel.Text="关闭";
                        } finally {
                            busy=false;
                            if(!dialog.IsDisposed) {
                                progress.Visible=false; action.Enabled=true;
                                if(install || cancelled) dialog.Close();
                                else if(!action.Visible || manual) {
                                    notes.Height=manual ? 100:48;
                                    cancel.Top=action.Top=notes.Bottom+14;
                                    dialog.ClientSize=new Size(424,cancel.Bottom+20);
                                    dialog.Top=Top+(Height-dialog.Height)/2;
                                }
                            }
                        }
                    }
                };
                dialog.Shown+=run; action.Click+=run; dialog.ShowDialog(this);
                if(install) Close();
            }
        } finally { checking=false; }
    }
}
