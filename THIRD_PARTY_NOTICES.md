# 第三方依赖与资源清单

构建依赖的版本记录在 [dependencies.json](dependencies.json)。更新依赖时一并检查其来源、分发内容和随包声明。

| 依赖或资源 | 用途 | 仓库和便携包 |
| --- | --- | --- |
| PixiJS Legacy 7.4.3 | WebView2 内的动效 | 内嵌脚本，保留 [PixiJS 许可](src/SAITRI/assets/pixi/LICENSE-PixiJS.txt) |
| Microsoft.Web.WebView2 1.0.3650.58 | 托管组件与三种架构的加载器 | 构建时还原，内嵌到程序，附 [许可](src/SAITRI/assets/webview2/LICENSE-WebView2.txt) 与 [声明](src/SAITRI/assets/webview2/NOTICE-WebView2.txt)。运行时由系统提供 |
| Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3 | 编译引用 | 仅构建时还原，引用程序集不随包交付 |
| Keyline Icons | 历史版本的图标来源声明 | 仓库和便携包保留 [Keyline 许可](src/SAITRI/assets/icons/LICENSE-Keyline.txt)。当前程序使用[夜绽图标](design/nocturne/icons) |
| 猫啃团圆体 | 历史字体声明 | 保留 [OFL 文本](src/SAITRI/assets/fonts/OFL-MaoKen-TangYuan.txt)。当前源码使用系统字体回退，便携包未附字体文件 |
