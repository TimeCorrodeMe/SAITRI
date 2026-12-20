# SAITRI

管理画笔、直接试画，随时查键位。适用于 Windows 上的 PaintTool SAI 2 和 Adobe Photoshop。任务栏显示简称 **SATRI**。

[下载最新版](https://github.com/TimeCorrodeMe/SAITRI/releases/latest)　·　[使用说明](docs/使用说明.txt)　·　[版本变化](CHANGELOG.md)

![SAI2 键位编辑器](docs/images/shortcuts.png)

## 开始使用

| 下载 | 操作 |
| --- | --- |
| **SATRI-Setup.exe** | 选择安装目录，按需创建桌面快捷方式。只为当前 Windows 账户安装。 |
| **SATRI-Portable.zip** | 将全部文件解压到可写目录，打开 `SAITRI.exe`。 |

需要 .NET Framework 4.8，部分动效使用 Microsoft Edge WebView2。绘画软件需自行安装。

按 **Ctrl + Alt + 反引号**（数字 1 左侧的键）收起或呼出速查窗。点右上角展开主窗口，选 SAI2 或 Photoshop。两个工作区的键位手册、画笔和统计分别保存。

## 画笔与快捷键

- 在「画笔管理」中按住卡片预览试画。抬笔后恢复原样张或接着回放。试画使用本地模拟，宿主实测图另有标识。
- 在「内置笔刷」里挑选[角色插画](docs/角色插画.md)或[基础练习](docs/基础练习.md)。可单独重播、暂停和慢放。导入到 SAI2 前请保存画布并退出 SAI2。
- 在「SAI2 → 快捷键 → SAI2 键位」核对配置，点「关联并设置」。选择工具或分组，在「点击录入」后按键，再点「同步到 SAI2」。
- **工具单键**由 SATRI 备份后写入。正在绘画时，保持 SATRI 运行并停留在 SAI2 工作区，正常退出 SAI2 后自动写入。可取消待同步项或恢复原键。
- **工具组合键和命令映射**由 SATRI 在 SAI2 画布上响应，需保持 SATRI 运行。Photoshop 的快捷键手册可独立编辑。

## 更新与卸载

从系统托盘退出 SATRI，备份原目录。安装版直接运行新版安装程序，沿用原安装位置。便携版请按[迁移说明](docs/使用说明.txt)保留自己的数据。卸载安装版会保留个人画笔、手册、统计和备份。

![安装位置和桌面快捷方式选项](docs/images/setup.png)

## 从源码构建

在 Windows PowerShell 中打开项目根目录。首次构建会还原 [NuGet 构建依赖](dependencies.json)。

```powershell
.\build.ps1
.\test.ps1
.\package.ps1
```

预览安装包和便携包生成于 `artifacts\preview`。打包脚本会重跑测试，使用隔离目录和模拟配置。

[构建和验证](CONTRIBUTING.md)　·　[第三方组件许可](THIRD_PARTY_NOTICES.md)
