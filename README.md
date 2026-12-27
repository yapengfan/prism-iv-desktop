# Prism IV Desktop

Windows 11 上的玻璃 Dock、窗口总览与文件管理器。保留熟悉的 Windows 应用，用一套可以调整的光带、边缘和线形图标串起日常操作。

**[下载 2.3.0 Beta 1 便携版](https://github.com/yapengfan/prism-iv-desktop/releases/download/v2.3.0-beta.1/Prism-IV-Desktop-v2.3.0-beta.1-win-x64.zip)**　·　[发布说明与校验值](https://github.com/yapengfan/prism-iv-desktop/releases/tag/v2.3.0-beta.1)　·　[恢复与卸载](docs/RECOVERY.md)　·　[从源码构建](docs/BUILD.md)

Windows 11 x64 · 中文界面 · GPL-3.0-only · 预发布版本，程序未签名

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/media/start-light.png">
  <img src="docs/media/start-dark.png" alt="东京午夜主题的首次启动窗口。可切换配色和明暗，保留原生任务栏或启用 Prism Dock。" width="760">
</picture>

## 先预览，再决定

1. 下载上方的 `win-x64.zip`，核对[校验值](https://github.com/yapengfan/prism-iv-desktop/releases/download/v2.3.0-beta.1/SHA256SUMS.txt)。完整解压到当前账户可写的本地空目录。请保留已有版本和备份。
2. 双击 `Prism.exe`。左右方向键切换配色，点日月按钮切换深浅。按 Esc 取消，不会启用桌面功能。只想看材质时，可在解压后的程序目录执行 `.\Prism.exe --preview`。
3. 选择「保留系统任务栏」打开控制中心，或选择「启用 Prism Dock」暂时隐藏主屏幕任务栏。另一个 Prism 桌面正在运行时，仅提供预览。
4. 单击托盘中的 Prism 图标或再次打开程序进入控制中心。首次使用时，登录自启、文件夹关联、Win+E、其他窗口外沿和系统联动均默认关闭。

校验下载包可在 PowerShell 中运行以下命令。请将结果与校验文件中相同文件名对应的一行比较。校验失败或来源不明时请勿运行。

```powershell
Get-FileHash .\Prism-IV-Desktop-v2.3.0-beta.1-win-x64.zip -Algorithm SHA256
```

## 日常使用

| 功能 | 操作 |
| --- | --- |
| Dock | 跟随系统固定项或拖动自定排序。使用本机应用图标，缺失时使用通用符号。通过右侧入口查看托盘、显示桌面、打开回收站 |
| 窗口 | 在总览中切换、排列或最小化窗口。可保存常用布局。兼容窗口可选圆角与细边 |
| 文件 | 标签页、列表、网格、分栏、预览、搜索、拖放、框选和回收站。试用无需改文件夹关联 |
| 外观 | 15 套配色，各有深浅两种表现。可调整圆角、玻璃浓度、Dock 与图标尺寸、贴边隐藏和动效 |
| 开机与负载 | 「系统入口」中手动开启登录自启。支持静默与 0、5、10、30 秒延迟。忙时可暂停装饰动效 |
| 原生面板 | 另行安装兼容 Windhawk 和六个模组后可联动任务栏、开始菜单、资源管理器、右键菜单、Windows 设置、通知与快捷设置 |

![控制中心的材质与外观页面和 Dock](docs/media/appearance.png)

![Prism 文件管理器的此电脑页面](docs/media/files.png)

图片由项目的 Windows 界面渲染。应用、磁盘和文件使用演示数据。**启用文件管理器后，文件操作会真实作用于磁盘。** 便携版没有内置第三方品牌图标、壁纸或参考视频。

## 系统联动与退出

基础功能可以独立使用。「系统联动」支持 **Windhawk 2.0 Beta 1 便携版**和[指定的六个模组版本](THIRD_PARTY_NOTICES.md)。需要自行准备并信任这些外部组件。选择目录后还要确认同步。首次写入前会备份，之后更改主题可自动更新支持的面板。遇到不兼容的版本或手动修改会停止自动覆盖。

当前版本不更换 Windows 系统文件。原生面板样式的覆盖范围随 Windows 版本变化。部分传统控件、第三方自绘窗口、受保护窗口和多屏组合可能保留原有外观。Windows 更新后请先确认兼容性。

**正常退出**会交还主屏任务栏。已有的登录项、文件夹关联和 Windhawk 设置会保留。**卸载前**请在原目录选择托盘菜单的「恢复 Windows…」，或运行 `.\Prism.exe --restore`，核对待处理项。完成前请勿移走程序或删除 `Backup`。

<details>
<summary>查看恢复窗口</summary>

![恢复确认页，包含任务栏、登录启动、文件夹入口及 Windhawk 备份选项](docs/media/recovery.png)

恢复过程中可选择还原六个模组的首次备份，或停用联动并保留当前效果。还原会覆盖之后的手动修改。若有中断记录，请先处理回退。详见[恢复说明](docs/RECOVERY.md)。

</details>

## 构建与反馈

在 Windows 11 x64 上使用 PowerShell 7、.NET 8 SDK、Windows SDK 和 Python 3.12。`.\build.ps1` 生成程序，`.\build.ps1 -Test -Package` 运行测试并打包。常规构建使用仓库里的主题数据，无需下载 Windhawk。

[构建与测试](docs/BUILD.md) · [设计与验收](DESIGN.md) · [本地数据与系统改动](PRIVACY.md) · [安全反馈](SECURITY.md) · [报告问题](https://github.com/yapengfan/prism-iv-desktop/issues)

## 致谢与许可

感谢[观默 @guanmo_ai](https://x.com/guanmo_ai)分享的配色和交互动效。欧泊系列采用作者公开标注的 10 组基础色值。玻璃质感参考了作者的演示与 [UI Moments](https://github.com/guanmo-ai/ui-moments)，文件和窗口交互参考了 [nearlyMac](https://github.com/laqfromchina-maker/nearlyMac)。详细来源、软件版本及许可见[第三方声明](THIRD_PARTY_NOTICES.md)。

Copyright © 2026 yapengfan and Prism IV Desktop contributors · [GNU GPL v3.0 only](LICENSE)

## English quick start

Prism IV Desktop is a portable Dock, window overview and file manager for Windows 11 x64. The interface is in Simplified Chinese. Download the [unsigned beta](https://github.com/yapengfan/prism-iv-desktop/releases/tag/v2.3.0-beta.1), verify the ZIP against `SHA256SUMS.txt` and extract it to a new writable folder. Run `Prism.exe --preview` to explore all 15 palettes without changing the desktop. On first launch the left choice keeps the Windows taskbar. The right choice enables the Prism Dock. File operations affect real data. Windhawk integration is optional. Run `Prism.exe --restore` from the same folder before removing the app, and keep backups until recovery succeeds.
