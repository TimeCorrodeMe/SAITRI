# 构建与验证

在 Windows PowerShell 5.1 或 PowerShell 7 中进入仓库根目录。需要 .NET Framework 4.8。首次构建需要联网获取编译引用和 WebView2 SDK。

| 命令 | 结果 |
| --- | --- |
| `.\build.ps1` | 编译桌面程序 |
| `.\test.ps1` | 构建并运行 SAI2、Photoshop、图形、界面与快捷键离线回归 |
| `.\package.ps1` | 重跑测试，生成并验证预览版安装程序和便携包 |

如果下载的是 [v4.4.0 标签源码](https://github.com/TimeCorrodeMe/SAITRI/tree/v4.4.0)，请用 PowerShell 7 打包。也可在新开的 Windows PowerShell 5.1 窗口中执行下面两行，让 ZIP 路径使用正斜杠。当前主分支已修复此问题。

```powershell
[AppContext]::SetSwitch('Switch.System.IO.Compression.ZipFile.UseBackslash', $false)
.\package.ps1
```

主程序位于 [src/SAITRI](src/SAITRI)，安装与卸载共用[安装工具](tools/installer/README.md)。构建直接读取仓库中的矢量图。

新增适配场景时，使用合成数据覆盖问题。涉及热键、窗口或缓存时检查两个工作区。实机试画请用临时文档，单独记录绘画软件版本和输入方式。

日常修改写入[更新记录](CHANGELOG.md)的「未发布」。正式发版时更新 [VERSION](VERSION) 和发布说明，在干净检出中验证预览包后建立同版本的注释标签，在对应提交执行 `.\package.ps1 -Official`。正式版输出到 `dist`，已发布的版本保留原文件和标签。

提交前检查文件清单和差异，排除个人画笔、配置、统计、日志、备份、安装包和密钥。
