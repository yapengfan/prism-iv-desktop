# 设计与验收

Prism 以办公桌面为主。运行软件、找文件、切换窗口的路径尽量短。系统入口使用线形图标，应用保留本机提供的辨识特征。光带用于提示位置和交互，文件名、控制状态和操作结果始终优先。

## 颜色与材质

- `src/native/Art.cs` 中的 `Palettes` 是主题名称和色值的来源。保留已有索引。每个索引有深浅两种表现，`Theme.cs` 提供正文、次级文字、边线、强调色和选中态。
- `Glass.cs` 绘制表面、边缘、Dock 和玻璃滑钮。`ControlGlass.cs` 负责交互控件。使用同一色板完成冷暖折射和底部光带，避免给每个列表项重复描边。
- `Shelf.cs`、`DockArt.cs` 和 `UI.cs` 共同决定图标尺寸、命中范围、悬停和焦点。优先读取本机图标。缺失时使用通用符号或字母，避免在源码中放入第三方品牌图形。
- 列表和网格中的图片与视频直接使用 Windows 提供的缩略图。按原比例放入图标区域，不加蒙版、玻璃底板或主题色。选中反馈留在项目背景上。检查不同宽高比、深浅主题、缩放、滚动复用与缩略图缺失的情况。
- `src/shell-theme` 将主题映射到 Windows 原生面板。保持原有内容结构和文字可读性，支持减少动画。改变主题索引、颜色或模板后，按[构建说明](docs/BUILD.md)重建并审查全部配置。

## 轻量视觉与交互

- 窗口内容保持稳定底色。沿外轮廓画一条随 DPI 缩放的细线，保留左冷右暖的反射。文件窗口最大化和全屏不绘制外框。侧栏选中使用短竖线，控制中心当前页使用短下划线。不要给每个容器再叠加玻璃。
- `UI.Stroke` 按 32 单位画板的显示尺寸选择光学线宽。小图标至少 1.02 DIP，大图标至多 1.85 DIP。`FileArt` 使用 64 单位画板，线宽随目标尺寸连续变化，在列表和网格的所有缩放档位保留折角和类别记号。已有底色的应用方块直接作为圆角表面，透明应用保留原图，单色图标按需衬底。
- `Shelf` 的玻璃高度 68 DIP，图标按钮的命中范围仍为 68 × 72 DIP。系统图标直接绘制矢量，避免重复位图采样。运行指示点保留细衬边，125% 缩放时仍与滑动镜片分开。边缘露出、回收动画、系统托盘和工作区必须跟随实际位置。文件列表的滚动滑块静止时为 4 DIP，悬停时 6 DIP，拖动时 7 DIP。只改着色宽度，不压缩拖动区域。
- `UI` 仅复用只读图形和模板，不共享活控件。保留走访不同页面、明暗切换、主题预览和真实文件缩略图测试。`Glass` 只上传上一次成功提交和本次光带范围的并集，连续写入受阻时先零等待探测，保持上一个可见帧。
- 参考 [Apple 材质层级](https://developer.apple.com/design/human-interface-guidelines/materials)、[Fluent 图标](https://fluent2.microsoft.design/iconography/) 和 [Windows 材质](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/materials)。图形沿用 Prism 自有矢量和主题。

## 桌面预设

- `DesktopPreset.cs` 定义首次推荐的 18 项参数。黑曜缎面深色的索引为 2，Dock 为 90%，圆角为 10 px，玻璃浓度为 4。推荐和完整桌面的外观一致。轻量模式不接管任务栏或其他窗口的外沿。
- `FirstRun.cs` 使用独立的 `Theme.Paint` 给样例和控件着色。切换预览不能改变运行中的主题。方向键在预设组中切换预设，在组外切换配色。确认前允许取消。
- `PresetPanel.cs` 提供独立的「打开 Prism 文件」按钮，复用登录设置和联动入口。旧版关联仅允许恢复。首次启用和切换预设均不自动开启任何可选集成。已有开源版配置继续沿用，用户确认切换后才重设外观。

## 交互与性能

- 初次运行先预览，允许保留原任务栏。无论是否安装可选组件，退出和恢复入口必须可达。恢复操作以取消为初始焦点。未完成项要能区分，并保留重试入口。
- 重要按钮有辅助功能名称和键盘焦点反馈。按 Esc 可取消尚未确认的操作。滑块在两端、按下、禁用和键盘调整时应区分状态。避免仅凭高光或颜色表达结果。
- 用 `Theme.Animate` 和 `RenderBudget` 限制空转。检查空闲、前台高占用、电池、全屏、锁屏与恢复。停用动效后，位置和选中状态应直接落到最终值。
- 主屏幕底边只保留一条 Dock。检查桌面、最大化、分屏、全屏、弹出托盘、文件拖放和输入法候选窗。真实多屏和不同 DPI 需要另行实机验收。

## 提交视觉改动前

运行 `.\build.ps1 -Test`。检查 `src/native/qa` 中与本次更改对应的渲染图。覆盖深色、浅色、窄窗口、缩放、指针和键盘焦点。通过和失败的真实硬件场景要分别记下。只把审查过的示例渲染放入 `docs/media`。

| 示例 | 对应测试 | 数据 |
| --- | --- | --- |
| `start-dark.png` 和 `start-light.png` | `SetupTest` 下的 `Welcome-02D/L` | 默认推荐预设 |
| `light-mode.png`、`complete-mode.png` 和 `guide.png` | `SetupTest` 下的 `Welcome-LightL`、`Welcome-CompleteD`、`Guide-dark` | 轻量、完整和设置引导 |
| `cover.png` 和 `cover-compact.png` | `ShowcaseTest` 下的 `Showcase-night` 与 `Showcase-compact` | 黑曜缎面深色，演示任务和时间 |
| `palettes.png` | `ShowcaseTest` 下的 `Showcase-palettes` | 15 组原生材质样例 |
| `appearance.png` | `ShowcaseTest` 下的 `Showcase-day` | 黑曜缎面浅色，演示任务和时间 |
| `files.png` | `FileTest` 下的 `FileCheck-*/home` | 示例目录、磁盘名与容量 |
| `recovery.png` | `SetupTest` 下的 `Restore-confirm` | 可重试的模拟恢复计划 |

不得将私人桌面截图、用户日志、工作用文件或可识别的应用内容加入展示图。
