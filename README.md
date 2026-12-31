<picture>
  <source media="(max-width: 640px)" srcset="docs/media/cover-compact.png">
  <img src="docs/media/cover.png" width="100%" alt="Prism IV Desktop 2.3.5。黑曜缎面深色的控制中心和玻璃 Dock。">
</picture>

<p align="center">
  <strong><a href="https://github.com/yapengfan/prism-iv-desktop/releases/download/v2.3.5/Prism-IV-Desktop-v2.3.5-win-x64.zip">下载便携版</a></strong>&nbsp; · &nbsp;<a href="https://github.com/yapengfan/prism-iv-desktop/releases/tag/v2.3.5">发布说明</a>&nbsp; · &nbsp;<a href="docs/GALLERY.md">预览</a>&nbsp; · &nbsp;<a href="docs/RECOVERY.md">恢复</a>
</p>

**Prism IV Desktop** 为 Windows 11 x64 提供玻璃 Dock、窗口总览和文件管理器。回到桌面时 Dock 常显，窗口最大化时自动收起，鼠标靠近底边即可唤出。

**2.3.5 为窗口和图标减轻了视觉负担。** 文件窗口采用单线轮廓，最大化时收起边线。Dock 保留原有点击范围，收窄玻璃和流光。控制中心用短线标记当前页，各项开关配有独立图标。

从 Dock 或控制中心打开独立的 Prism 文件。双击文件夹、Win+E、浏览器下载及其他应用的「在文件夹中显示」沿用 Windows 设置。图片和视频保留系统原生缩略图。[从旧版升级](docs/RECOVERY.md)时请先保留原目录和备份。

## 选择你的桌面

首次打开默认选中 **Prism 推荐**。选择预设后，可以先试配色和明暗，再决定是否应用。

- **轻量模式**　保留 Windows 任务栏和原有窗口外沿，使用 Prism 控制中心与文件管理器，关闭装饰动效。
- **Prism 推荐**　黑曜缎面深色、90% Dock、10 px 圆角和浓雾玻璃，配合双色图标、流光与漏斗动效。
- **完整桌面**　沿用推荐外观，引导设置文件管理器、登录启动和系统联动。每一项都可以跳过。

[对比三种预设](docs/GALLERY.md) · 在「桌面预设 → 切换预设」随时重选。重新应用会重设外观和 Dock，保留已有的登录项和联动选择。

## 一条 Dock，十五套配色

每套都有深浅两种表现。黑曜缎面的反光更克制，东京午夜使用青色与暖金色光带。Dock 和文件图标可以分别缩放。

![15 套配色的 Dock 玻璃、选中态与双色图标对照，按程序内顺序排列](docs/media/palettes.png)

## 开始使用

1. 下载 `win-x64.zip`，核对 [SHA-256](https://github.com/yapengfan/prism-iv-desktop/releases/download/v2.3.5/SHA256SUMS.txt)。2.3.5 正式版使用简体中文界面，**程序未签名**。将压缩包完整解压到当前账户可写的本地空目录。
2. 双击 `Prism.exe`。用配色名称两侧的箭头浏览，日月按钮切换明暗。按 Esc 取消。已有另一份 Prism 在运行时，只能预览。你也可以主动运行 `.\Prism.exe --preview`。
3. 选好预设后点击右下角按钮。推荐和完整桌面会启用兼容窗口圆角与桌面选中描边。Dock 暂时隐藏主屏任务栏，正常退出时恢复。单击托盘中的 Prism 图标或再次打开程序进入控制中心。

**只想使用文件管理器？** 在解压目录运行 `.\Prism.exe --files-show` 即可，不启动 Dock。也可以为 `Prism.exe` 创建快捷方式，在目标末尾的引号外加上空格和 `--files-show`。登录启动和 Windhawk 联动仍需单独开启。

<details>
<summary>在 PowerShell 中核对下载包</summary>

```powershell
Get-FileHash .\Prism-IV-Desktop-v2.3.5-win-x64.zip -Algorithm SHA256
```

请将结果与校验文件中同名 ZIP 的一行比较。校验失败或来源不明时请勿运行。

</details>

## 日常操作

| 功能 | 使用方式 |
| --- | --- |
| Dock | 跟随 Windows 固定项或拖动调整顺序，使用本机应用图标。右侧提供托盘、显示桌面和回收站入口 |
| 窗口 | 在总览中切换、排列或保存布局。选择贴边隐藏时，在屏幕底边稍停即可唤出 Dock |
| 文件 | 使用标签页、列表、网格、分栏、搜索、预览、拖放和框选。支持独立启动和从 Dock 唤回 |
| 登录与负载 | 支持静默启动，立即或延迟 5、10、30 秒加载。忙时可暂停装饰动效 |
| 系统面板 | 可选联动任务栏、开始菜单、资源管理器、右键菜单、Windows 设置、通知与快捷设置 |

![东京午夜配色的 Prism 文件管理器，显示常用文件夹和示例磁盘](docs/media/files.png)

展示图使用程序的实际组件和示例数据。**运行程序后，文件操作会真实作用于磁盘。** 便携版不内置第三方品牌图标、壁纸或参考视频。

## 系统联动与退出

基础功能可以独立使用。「系统联动」支持 **Windhawk 2.0 Beta 1 便携版**和[指定的六个模组版本](THIRD_PARTY_NOTICES.md)。需要自行准备并信任这些外部组件。选择目录后还要确认同步。首次写入前会备份，之后更改主题可自动更新支持的面板。遇到不兼容的版本或手动修改会停止自动覆盖。

[兼容性和测试记录](docs/COMPATIBILITY.md)列出了 Windows 11 25H2 单屏实测结果和多屏布局模拟范围。Dock 位于主屏。当前版本不更换 Windows 系统文件。原生面板样式的覆盖范围随 Windows 版本变化。部分传统控件、第三方自绘窗口、受保护窗口和多屏组合可能保留原有外观。Windows 更新后请先确认兼容性。

**退出 Dock** 会交还主屏任务栏。打开的文件窗口和正在进行的操作会继续运行。要完全退出，请等文件操作完成后关闭文件窗口。已有的登录项和 Windhawk 设置会保留。**卸载前**请在原目录选择托盘菜单的「恢复 Windows…」，或运行 `.\Prism.exe --restore`，核对待处理项。完成前请勿移走程序或删除 `Backup`。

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

Prism IV Desktop is a portable glass Dock, window overview and file manager for Windows 11 x64. The interface is in Simplified Chinese. Download the [unsigned 2.3.5 release](https://github.com/yapengfan/prism-iv-desktop/releases/tag/v2.3.5), check the ZIP against `SHA256SUMS.txt`, then extract it to a writable folder. Run `Prism.exe --preview` to try all three presets and 15 palettes without applying changes.

Light keeps the Windows taskbar. Recommended starts with Obsidian Satin and a 90% edge-hiding Dock. Complete adds an optional setup guide. Run `Prism.exe --files-show` for files only. Windows keeps folder handling, Win+E and browser downloads. Sign-in startup and Windhawk sync are opt-in. The file manager runs in a separate process and uses Windows thumbnails for local images and videos. File operations affect real data. Close file windows separately after transfers finish. Use `Prism.exe --restore` from the same folder before removal, and keep backups until recovery succeeds.
