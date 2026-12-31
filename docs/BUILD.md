# 构建与验证

目标平台是 Windows 11 x64，使用系统自带的 .NET Framework 4.8 或更高版本。**只运行便携程序无需开发工具**。

## 开发环境

| 组件 | 本次使用 |
| --- | --- |
| Windows | 11 25H2，Build 26200，x64 |
| PowerShell | 7.7.0 x64 |
| .NET SDK | 8.0.201 x64，使用 SDK 中的 Roslyn 编译器 |
| Windows SDK | 10.0.26100.0，需要 UnionMetadata 目录下的 Windows.winmd |
| Python | 3.12.10，命令为 `python`，常规构建只用标准库 |
| PyYAML | 6.0.4，仅在选择重建主题时需要 |

需要完整的 Windows 桌面环境。本项目使用 Windows 的 .NET Framework 运行时引用、WPF、Windows Runtime 和系统 SDK。编译脚本从标准安装目录中选择最高版本的 x64 SDK。建议在本地可写的短路径中解压或检出标签。

```powershell
git clone --branch v2.3.5 --depth 1 https://github.com/yapengfan/prism-iv-desktop.git
Set-Location .\prism-iv-desktop
.\build.ps1
.\src\native\bin\Prism.exe --preview
```

程序默认输出到 `src/native/bin/Prism.exe`。`--preview` 只打开预设和材质预览。请勿在正在使用的桌面版本目录内构建或测试。

## 运行测试

```powershell
.\build.ps1 -Test
.\build.ps1 -Test -SkipPressure
.\build.ps1 -Package
.\build.ps1 -Test -Package
```

以上是四种独立用法。`-Test` 运行组件、模拟联动、文件操作、隔离窗口、启动与恢复、性能及最终程序入口测试。高负载测试会短时增加 CPU 占用，忙碌时可选 `-SkipPressure`。`-Package` 会对实际程序做入口和 Dock 检查，再生成便携 ZIP 与同名 `.sha256` 文件。正式打包使用最后一种组合，不跳过压力测试。

- `src/native/verify.ps1` 编译测试程序。需要真实窗口的检查通过 `qa/LiveSmoke.cs` 在临时 Windows 桌面上运行。测试不会主动切换到该桌面。此处的临时桌面和虚拟机的隔离能力不同，仍使用当前账户的文件权限。
- `qa/SyncTest.cs` 使用模拟 Windhawk 接口和临时快照测试 30 × 6 个配置、版本拒绝、回读、失败回退与外部修改冲突。无需在开发机安装或启动 Windhawk。
- `qa/SetupTest.cs` 覆盖三种预设和 30 种深浅配色组合，检查默认参数、100% 至 200% 渲染、窄窗口、同目录保护、键盘可达性、取消与保存失败回退。`qa/PackageTest.cs` 还会从发布 ZIP 的副本测试预览、取消恢复和单 Dock 启动。`qa/LiveSmoke.cs` 轮询测试窗口，检查重复 Dock、旧顶栏和正常退出。
- `qa/LoginPanelTest.cs` 使用临时目录验证引导页和系统入口的登录设置互通。`qa/ShowcaseTest.cs` 用程序的真实组件和示例数据生成封面与配色对照，过程不截取桌面。
- 测试生成的程序、PNG、临时目录和日志位于 `src/native/qa` 或临时目录。不要提交它们。产品图标由 `qa/ProductTest.cs` 从棱镜路径绘制，测试副本位于 `qa/prism-rendered.ico`。编译用图标为已经检入的 `src/native/prism.ico`。
- 便携版只使用 `scripts/package.ps1` 列出的六个文件。归档后读回每项并核对散列。默认构建不签名、不上传，也不修改启动项和系统主题。
- `qa/LifecycleTest.cs` 在临时目录创建 Windows 注册表文件，用进程私有的句柄模拟旧版打开和浏览命令并测试恢复，使用临时快捷方式测试登录项。数据仅在临时文件中，不会修改实际文件夹关联或登录项。需要 Windows 的 `offreg.dll`。对应接口见微软的 [ORCreateHive](https://learn.microsoft.com/en-us/windows/win32/devnotes/orcreatehive) 和 [RegLoadAppKey](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regloadappkeyw)。
- `qa/DisplayFitTest.cs` 检查当前屏幕工作区，并在 196 组模拟坐标中检查窗口、分屏与托盘位置。覆盖范围见[兼容性记录](COMPATIBILITY.md)。
- `qa/GlassBusyTest.cs` 在离屏位图上模拟合成器未归还缓冲区，检查上一帧是否保留、锁是否配对、恢复后的像素是否一致。此测试依赖 .NET Framework 4.8 的 WPF 内部字段，仅编译进测试程序。
- `qa/MediaThumbnailTest.cs` 用示例媒体检查 Windows 缩略图。生成结果取决于测试机安装的缩略图处理程序。
- `qa/FilePeerTest.cs` 在隔离桌面中短暂阻塞测试文件窗口，检查 Dock 的响应、超时处理和文件窗口复用。`qa/DriveDispatchTest.cs` 检查磁盘读取失败、关闭窗口与过期回调。
- `qa/DockPressureTest.cs` 用临时绘制对象和模拟读数检查资源保护、冷却和恢复。`qa/BoardSoakTest.cs` 重复开关控制中心、切换页面与调整缩放，检查空闲后是否停止绘制。
- `qa/BinTest.cs` 在隔离桌面中给文件窗口加载两万条模拟记录，验证绘制受阻时重复请求、异步完成和列表刷新的行为。模拟写入不会调用系统清空或还原命令。

## 可选的 Windhawk 命令行测试

仅在本地已有可信的 Windhawk 2.0 Beta 1 便携版、[指定的六份模组源码](../THIRD_PARTY_NOTICES.md)与默认便携目录结构时使用。将下方的示例路径替换为该便携版目录。无需下载或启动第二套 Windhawk。

```powershell
$portable = 'C:\Tools\Windhawk'
Push-Location .\src\native
try {
    $sources = @((Get-ChildItem -File -Filter '*.cs').Name)
    .\compile.ps1 -Main Prism.PortableSyncTest -Out qa\PortableSyncTest.exe -Console -Files ($sources + 'qa\PortableSyncTest.cs')
    .\qa\PortableSyncTest.exe $portable
    if ($LASTEXITCODE) { throw 'Portable CLI test failed' }
} finally {
    Pop-Location
}
```

程序只从指定目录读取输入。先核对两个程序、核心库和模组源码，再向全新的临时目录复制必要文件并生成六个关闭的测试配置。真实 CLI 使用 `--app-root` 指向该临时目录，执行预检、写入、启用状态切换、回读和还原。测试不复制原配置或模组 DLL，不启动引擎，也不会连接当前桌面的外壳。按需单独运行，普通构建无需此软件。

## 可选的发行签名

**GitHub 上的 2.3.5 便携包未签名。** 默认构建不接触证书。发行维护者如已有当前用户证书库中的可信代码签名证书，可用下面的命令构建另行签名的副本。两个变量分别代表证书指纹和维护者信任的 HTTPS 时间戳服务。签名会向该服务申请时间戳。

```powershell
.\build.ps1 -Test -Package -SigningThumbprint $thumbprint -TimestampServer $timestampServer
```

脚本只使用指定证书，不接收私钥或密码。通过 [Windows SDK SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool) 请求 SHA-256 文件签名和 RFC 3161 时间戳，再验证签名、证书指纹与时间戳。请求签名失败会终止打包，旧的归档可能仍在 `artifacts`。签名后的文件与未签名构建具有不同的散列。

## 从主题源文件重建

普通构建使用仓库中的 `src/shell-theme/profiles.json`。`pack_profiles.py` 将它打包为资源嵌入程序。以下可选步骤适合主题开发者。

1. 单独取得 [windhawk-mods 指定提交](https://github.com/ramensoftware/windhawk-mods/tree/88b19e106851e810d90f0962f69c327f8fb054b2) 的 `mods` 目录，或仅下载 [upstream.json](../src/shell-theme/upstream.json) 列出的 6 个 `*.wh.cpp` 原文件。上游检出目录可与本仓库并列。
2. 在安装了 PyYAML 的 Python 环境里执行以下命令。脚本离线工作，不编译或运行 C++。不要使用 Python 优化模式。
3. 默认只比对。只有明确需要更新预设时才添加 `--write`，并审查生成结果后重新构建。

```powershell
python -B .\scripts\regenerate_themes.py --mods ..\windhawk-mods\mods
```

生成器把换行规范化为 LF，核对每个上游文件及其设置声明的 SHA-256，在临时目录提取声明、读取本项目的模板和 `Art.cs`，再检查 15 套深浅主题的结构、字段和生成结果。临时声明不会进入仓库。本标签的 `profiles.json` SHA-256 为 `c09a72f98c0cb28407eb68664bf6d9969cfaec2e3d53ed11b8438390db68a34a`。

## 可复核的范围

编译使用确定性选项，归档固定文件顺序和时间。不同 SDK、系统引用和压缩库版本仍可能影响字节结果。请按发布页校验下载的包。在相同环境中，可以用上面的命令重建并比较 `Prism.exe` 的 SHA-256。

视觉回归在测试进程中使用 WPF 离屏渲染。锁屏或没有可用显示器时，WPF 可能生成全透明的位图。编译脚本仅为 QA 目录中的测试程序写入同名的 .exe.config，让这些进程在无显示设备时仍可渲染。这个选项不进入便携包，也不会更改 Windows 全局设置。

`OpticsTest` 检查 15 套主题的深浅两种模式、6 档 DPI 的轮廓计算、7 种符号尺寸、10 种文件图标尺寸和选中态配色。`DockPressureTest` 另外在 80%、100%、115% 和 125% 四档检查运行指示点、悬停镜片间距及点击区域。`GlassBusyTest` 逐像素核对局部上传的光带，模拟合成器连续繁忙和较长时间无法写入时的恢复。

隔离测试无法覆盖所有显卡、缩放组合、第三方软件、设备策略或 Windows 更新。实机检查请使用专门的测试账户，分别覆盖普通用户、无 Windhawk、登录和注销、任务栏恢复、无 D 盘、多屏与不同 DPI。先阅读[恢复说明](RECOVERY.md)。
