param([switch]$Test)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$options='/nologo','/optimize+','/platform:x64','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/win32icon:Memo.ico','/resource:Badge.png,Badge.png','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','Installer.cs','Updates.cs','Window.cs','Ui.cs','Attachments.cs','Store.cs','Memo.cs'
& $csc /target:winexe /out:Memo.exe @options
if ($LASTEXITCODE) { throw 'Build failed' }
if ($Test) {
    & $csc /main:Checks /out:Checks.exe @options Checks.cs
    if ($LASTEXITCODE) { throw 'Test build failed' }
    .\Checks.exe
    if ($LASTEXITCODE) { throw 'Checks failed' }
}
