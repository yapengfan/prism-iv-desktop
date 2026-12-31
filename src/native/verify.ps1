param([switch]$SkipPressure)
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try{
    $production = @((Get-ChildItem -File -Filter "*.cs").Name)
    function Invoke-PrismCheck([string]$name,[string]$binary=$name) {
        & .\compile.ps1 -Main "Prism.$name" -Out "qa\$binary.exe" -Files ($production+"qa\$name.cs") -Console
        & ".\qa\$binary.exe"
        if($LASTEXITCODE){throw "$name failed with $LASTEXITCODE"}
    }
    function Invoke-PrismPrivate([string]$name,[string]$log) {
        & .\compile.ps1 -Main "Prism.$name" -Out "qa\$name.exe" -Files ($production+"qa\$name.cs")
        & .\qa\LiveSmoke.exe ".\qa\$name.exe" --smoke
        $result=$LASTEXITCODE
        Get-Content -LiteralPath "qa\$log.log" -Encoding utf8
        if($result){throw "$name failed with $result"}
    }
    Invoke-PrismCheck ProductTest
    Invoke-PrismCheck OpticsTest
    Invoke-PrismCheck ShowcaseTest
    Invoke-PrismCheck ResourceTest
    Invoke-PrismCheck DockCostTest
    Invoke-PrismCheck GlassBusyTest
    Invoke-PrismCheck ShellCostTest
    Invoke-PrismCheck PreviewCostTest
    Invoke-PrismCheck MetadataCostTest
    Invoke-PrismCheck FolderLinksTest
    Invoke-PrismCheck StandaloneFilesTest
    Invoke-PrismCheck LoginStartupTest
    Invoke-PrismCheck DriveDispatchTest
    Invoke-PrismCheck FileTest
    Invoke-PrismCheck StyleTest
    Invoke-PrismCheck ControlGlassTest
    Invoke-PrismCheck OpsTest ops
    Invoke-PrismCheck DisplayFitTest
    Invoke-PrismCheck FlyoutTest
    Invoke-PrismCheck SyncTest
    Invoke-PrismCheck FileActionsTest
    Invoke-PrismCheck FunnelTest
    & .\compile.ps1 -Main Prism.MissionTest -Out qa\MissionTest.exe -Console -Files @('Mission.cs','Art.cs','UI.cs','Theme.cs','Glass.cs','qa\MissionTest.cs')
    & .\qa\MissionTest.exe
    if($LASTEXITCODE){throw 'Mission input test failed'}
    & .\compile.ps1 -Main Prism.MissionPerfTest -Out qa\MissionPerfTest.exe -Console -Files @('Mission.cs','Art.cs','UI.cs','Theme.cs','Glass.cs','qa\MissionTest.cs','qa\MissionPerfTest.cs')
    & .\qa\MissionPerfTest.exe
    if($LASTEXITCODE){throw 'Mission preview retention failed'}
    & .\compile.ps1 -Icon prism.ico -Main Prism.InteractionTest -Out 'qa\InteractionTest.exe' -Files ($production+'qa\InteractionTest.cs')
    & .\compile.ps1 -Main Prism.LiveSmoke -Out 'qa\LiveSmoke.exe' -Files @('qa\LiveSmoke.cs') -Console
    Invoke-PrismPrivate SetupTest setup
    Invoke-PrismPrivate LoginPanelTest login-panel
    Invoke-PrismPrivate IdlePollTest idle-poll
    Invoke-PrismPrivate DockPressureTest dock-pressure
    Invoke-PrismPrivate FilePeerTest file-peer
    Invoke-PrismPrivate BoardSoakTest board-soak
    Invoke-PrismPrivate FileIconsTest file-icons
    Invoke-PrismPrivate MediaThumbnailTest media-thumbnail
    Invoke-PrismPrivate BrowserPerfTest browser-perf
    Invoke-PrismPrivate SortGestureTest sort-gesture
    Invoke-PrismPrivate WatchPerfTest watch-perf
    Invoke-PrismPrivate AnimationBudgetTest animation-budget
    Invoke-PrismPrivate OfficeTest office
    if($SkipPressure){Write-Output 'Pressure fixture explicitly skipped for this run'}
    else{Invoke-PrismPrivate PressureTest pressure}
    & .\compile.ps1 -Main Prism.QuickRailTest -Out 'qa\QuickRailTest.exe' -Files ($production+'qa\QuickRailTest.cs')
    & .\qa\LiveSmoke.exe .\qa\QuickRailTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\quick-rail.log -Encoding utf8
    if($result){throw "Native XAML island failed with $result"}
    & .\qa\LiveSmoke.exe .\qa\InteractionTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\interaction.log -Encoding utf8
    if($result){throw "Isolated control test failed with $result"}
    & .\compile.ps1 -Main Prism.DragDesktopTest -Out 'qa\DragDesktopTest.exe' -Files ($production+'qa\DragDesktopTest.cs')
    & .\qa\LiveSmoke.exe .\qa\DragDesktopTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\drag-desktop.log -Encoding utf8
    if($result){throw "Isolated marquee and drop checks failed with $result"}
    & .\compile.ps1 -Main Prism.BinTest -Out 'qa\BinTest.exe' -Files ($production+@('qa\BinTest.cs','qa\GlassBusyTest.cs'))
    & .\qa\LiveSmoke.exe .\qa\BinTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\bin-test.log -Encoding utf8
    if($result){throw "Isolated Recycle Bin checks failed with $result"}
    & .\compile.ps1 -Main Prism.HoverBandTest -Out 'qa\HoverBandTest.exe' -Files ($production+'qa\HoverBandTest.cs')
    & .\qa\LiveSmoke.exe .\qa\HoverBandTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\hover-band.log -Encoding utf8
    if($result){throw "Isolated hover checks failed with $result"}
    & .\compile.ps1 -Main Prism.DockMotionTest -Out 'qa\DockMotionTest.exe' -Files ($production+'qa\DockMotionTest.cs')
    & .\qa\LiveSmoke.exe .\qa\DockMotionTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\motion.log -Encoding utf8
    if($result){throw "Isolated motion checks failed with $result"}
    & .\compile.ps1 -Main Prism.EdgeDockTest -Out 'qa\EdgeDockTest.exe' -Files ($production+'qa\EdgeDockTest.cs')
    & .\qa\LiveSmoke.exe .\qa\EdgeDockTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\edge-dock.log -Encoding utf8
    if($result){throw "Edge motion or work area checks failed with $result"}
    Invoke-PrismPrivate EdgeMenuTest edge-menu
    & .\compile.ps1 -Main Prism.OrderTest -Out 'qa\OrderTest.exe' -Files ($production+'qa\OrderTest.cs')
    & .\qa\LiveSmoke.exe .\qa\OrderTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\order.log -Encoding utf8
    if($result){throw "Isolated dock layout checks failed with $result"}
    & .\compile.ps1 -Main Prism.MissionLiveTest -Out 'qa\MissionLiveTest.exe' -Files ($production+'qa\MissionLiveTest.cs')
    & .\qa\LiveSmoke.exe .\qa\MissionLiveTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\mission-live.log -Encoding utf8
    if($result){throw "Window grouping test failed with $result"}
    & .\compile.ps1 -Main Prism.PreviewTest -Out 'qa\PreviewTest.exe' -Files ($production+'qa\PreviewTest.cs')
    & .\qa\LiveSmoke.exe .\qa\PreviewTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\preview.log -Encoding utf8
    if($result){throw "Isolated file preview checks failed with $result"}
    & .\compile.ps1 -Main Prism.RouteTest -Out 'qa\RouteTest.exe' -Files ($production+'qa\RouteTest.cs') -Console
    & .\qa\LiveSmoke.exe .\qa\RouteTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\routes.log -Encoding utf8
    if($result){throw "Isolated folder dispatch failed with $result"}
    & .\compile.ps1 -Main Prism.EdgePolicyTest -Out 'qa\EdgePolicyTest.exe' -Files ($production+'qa\EdgePolicyTest.cs')
    & .\qa\LiveSmoke.exe .\qa\EdgePolicyTest.exe --smoke
    $result=$LASTEXITCODE
    Get-Content -LiteralPath .\qa\edge-policy.log -Encoding utf8
    if($result){throw "Isolated window edge check failed with $result"}
    & .\compile.ps1 -Icon prism.ico
    & .\compile.ps1 -Main Prism.LifecycleTest -Out 'qa\LifecycleTest.exe' -Files ($production+'qa\LifecycleTest.cs') -Console
    & .\qa\LifecycleTest.exe .\bin\Prism.exe
    if($LASTEXITCODE){throw 'Isolated portable lifecycle failed'}
    & .\compile.ps1 -Main Prism.PackageTest -Out 'qa\PackageTest.exe' -Console -Files @('qa\LiveSmoke.cs','qa\PackageTest.cs')
    & .\qa\PackageTest.exe .\bin\Prism.exe
    if($LASTEXITCODE){throw 'Packaged entry points failed'}
    & .\qa\LiveSmoke.exe .\bin\Prism.exe --smoke
    if($LASTEXITCODE){throw 'Isolated release Dock failed'}
    Write-Output 'Prism build and component checks passed.'
}finally{Pop-Location}
