# Prism IV Desktop · 来源与第三方声明

Copyright (c) 2026 yapengfan and Prism IV Desktop contributors

Prism IV Desktop 的原创代码以 **GPL-3.0-only** 提供，见 [LICENSE](https://github.com/yapengfan/prism-iv-desktop/blob/v2.3.0-beta.1/LICENSE)。本次分发对应的[完整源码、构建脚本和测试](https://github.com/yapengfan/prism-iv-desktop/tree/v2.3.0-beta.1)可在同一[发布页](https://github.com/yapengfan/prism-iv-desktop/releases/tag/v2.3.0-beta.1)免费下载。适用范围以各自许可和权利人为准。

## 视觉与交互

- 感谢[观默 @guanmo_ai](https://x.com/guanmo_ai)分享配色与交互设计。欧泊系列 10 套各使用了作者演示中标注的 4 个基础色值。东京午夜、深空钴蓝、香港 1962、巴黎晨光参考了 Optical Kit 画面与早期色样。黑曜缎面根据光感另行调色。相关参考包括[光带与边缘](https://x.com/guanmo_ai/status/2135587451095912524)、[配色示例](https://x.com/guanmo_ai/status/2132777694077010273)、[玻璃面板](https://x.com/guanmo_ai/status/2135658670147166363)和 [UI Moments](https://github.com/guanmo-ai/ui-moments)。
- [nearlyMac v0.3.5](https://github.com/laqfromchina-maker/nearlyMac/tree/v0.3.5) 提供了 Dock、文件浏览和不同窗口协作的交互参考。[Lume Desktop](https://github.com/HloongDev/Lumedesktop) 用于比较 Windows 桌面的实现思路。[chris-skills](https://github.com/tinydesign-wq/chris-skills) 用于设计方法参考。
- Prism 的 WPF 绘制、主题转换与控件反馈位于本项目源码。未随包分发参考视频、音乐、壁纸、参考项目的程序或品牌图标集。应用图标由用户本机的应用或系统提供。项目使用自身的三角棱镜图案和通用线框图标。各软件和平台名称仅用于说明对应功能，相关商标与素材权利归各自所有者。
- 本项目为独立项目，与上述作者及 Microsoft、Apple 没有隶属或官方合作关系。参考外部设计不代表获得了其媒体文件的再分发许可。

## 可选的 Windows 界面联动

[Windhawk](https://github.com/ramensoftware/windhawk) 及下列模组由用户另行安装和管理。便携包和源码仓库均不含 Windhawk 本体、模组程序、模组 C++ 源码或上游设置声明的独立副本。Prism 调用用户选择的本地 CLI，向现有模组传递主题配置。应用时会启用这六个模组，必要时启动外部引擎。请先阅读 [Windhawk 的许可](https://github.com/ramensoftware/windhawk/blob/main/LICENSE) 以及各模组的源码和说明。

以下版本用于制作和验证预设。许可标记沿用[上游源码的声明](https://github.com/ramensoftware/windhawk-mods/tree/88b19e106851e810d90f0962f69c327f8fb054b2/mods)。目标名称、属性和配置字段用于互操作。主题作者可通过[本地重建说明](https://github.com/yapengfan/prism-iv-desktop/blob/v2.3.0-beta.1/docs/BUILD.md)使用上游源文件核验这些字段。

| 模组源码 | 版本 | 作者 | 上游标记 |
| --- | --- | --- | --- |
| [Windows 11 Taskbar Styler](https://github.com/ramensoftware/windhawk-mods/blob/88b19e106851e810d90f0962f69c327f8fb054b2/mods/windows-11-taskbar-styler.wh.cpp) | 1.11.2 | m417z | GPL-3.0 |
| [Windows 11 Start Menu Styler](https://github.com/ramensoftware/windhawk-mods/blob/88b19e106851e810d90f0962f69c327f8fb054b2/mods/windows-11-start-menu-styler.wh.cpp) | 1.8 | m417z | GPL-3.0 |
| [Windows 11 File Explorer Styler](https://github.com/ramensoftware/windhawk-mods/blob/88b19e106851e810d90f0962f69c327f8fb054b2/mods/windows-11-file-explorer-styler.wh.cpp) | 1.7.2 | m417z | GPL-3.0 |
| [Explorer Translucent Menus](https://github.com/ramensoftware/windhawk-mods/blob/88b19e106851e810d90f0962f69c327f8fb054b2/mods/explorer-translucent-menus.wh.cpp) | 1.4.1 | alkali210 | GPL-3.0-or-later |
| [Windows 11 Settings Styler](https://github.com/ramensoftware/windhawk-mods/blob/88b19e106851e810d90f0962f69c327f8fb054b2/mods/windows-11-settings-styler.wh.cpp) | 1.2.1 | m417z | GPL-3.0 |
| [Windows 11 Notification Center Styler](https://github.com/ramensoftware/windhawk-mods/blob/88b19e106851e810d90f0962f69c327f8fb054b2/mods/windows-11-notification-center-styler.wh.cpp) | 1.8 | m417z | GPL-3.0 |

日历、通知、快捷设置及控件结构也参考了 [Windows 11 Notification Center Styling Guide](https://github.com/ramensoftware/windows-11-notification-center-styling-guide)。应用功能不依赖下载或执行远程脚本。

## 构建及运行环境

程序使用 Windows 提供的 .NET Framework、WPF、Windows Runtime、系统字体和桌面接口。编译工具、Windows SDK、PowerShell、Python 与可选的 [PyYAML](https://github.com/yaml/pyyaml) 均不随程序分发。可选主题生成器只在构建时使用 PyYAML。存放于源码中的 `profiles.json` 是 Prism 输出的 30 组界面配置。

## 参考项目许可记录

为保留原作者署名，下面列出两份参考项目仓库的 MIT 许可。它们适用于各自的项目。外部社交平台上的媒体资源另计。

### [UI Moments](https://github.com/guanmo-ai/ui-moments/blob/main/LICENSE)

```text
MIT License

Copyright (c) 2026 guanmo-ai

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### [nearlyMac](https://github.com/laqfromchina-maker/nearlyMac/blob/v0.3.5/LICENSE)

```text
MIT License

Copyright (c) 2026 laqfromchina-maker

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
