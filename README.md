# 日笺 · Memo

轻量、离线的 Windows 桌面备忘录，使用 C#、WinForms 和系统 SQLite，无需独立数据库服务。

- 按日期添加任务，勾选完成状态，查看每日进度。
- 保存跨日期的多行备忘，按历史日期回看任务和备忘。
- 按 `Ctrl + F` 搜索全部记录，回车执行，按 `Esc` 退出搜索。

## 下载

前往 [GitHub Releases 下载最新版](https://github.com/delis328/memo/releases/latest)，在 Assets 中选择 Windows x64 的 `.exe` 文件，下载后双击运行，无需安装。

## 构建与运行

在 Windows 10 x64 上使用 PowerShell 进入项目目录，确保系统提供 .NET Framework 4.x 的 64 位 C# 编译器及 `winsqlite3.dll`。

```powershell
.\build.ps1
.\Memo.exe
```

运行 `.\build.ps1 -Test` 可重新编译并执行测试。测试使用临时数据库，在项目目录中生成界面预览图。

## 数据保存

数据保存在 `%LOCALAPPDATA%\DailyMemo\memo.db`，不上传云端。关闭程序后再复制数据库备份。数据库未加密，请勿存放敏感信息。
