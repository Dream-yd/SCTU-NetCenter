#Requires -Version 5.1
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Assert-VmDesktop.ps1')
Add-Type -AssemblyName UIAutomationClient
$exe=$env:NETCENTER_TEST_EXE
if (-not $exe -or $env:NETCENTER_OFFLINE -ne '1' -or -not $env:NETCENTER_DATA_DIR -or
    $env:NETCENTER_INSTANCE_KEY -notlike 'hidden-*') { throw 'Expected an isolated tray' }

function Find-PanelItem([string]$label, [switch]$ById) {
    $property=if ($ById) { [Windows.Automation.AutomationElement]::AutomationIdProperty }
              else { [Windows.Automation.AutomationElement]::NameProperty }
    $condition=[Windows.Automation.PropertyCondition]::new($property,$label)
    for ($i=0;$i -lt 50;$i++) {
        $root=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$pidCondition)
        if ($root) {
            $item=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
            if ($item -and -not $item.Current.IsOffscreen) { return $item }
        }
        Start-Sleep -Milliseconds 100
    }
    throw "Missing item after tray reopen: $label"
}

function Wait-HiddenSignal([string]$Name, [int]$Seconds) {
    $signal=Join-Path $env:NETCENTER_DATA_DIR $Name
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $signal)) {
        $tray.Refresh()
        if ($tray.HasExited) { throw "Tray exited before $Name with code $($tray.ExitCode)" }
        if ($tray.MainWindowHandle -ne [IntPtr]::Zero) { throw "Background launch showed the panel before $Name" }
        if ($clock.Elapsed.TotalSeconds -ge $Seconds) { throw "Timed out waiting for $Name after $Seconds seconds" }
        Start-Sleep -Milliseconds 100
    }
}

$tray=Start-Process -FilePath $exe -ArgumentList '--pin','--background' -WindowStyle Hidden -PassThru
try {
    $pidCondition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$tray.Id)
    # A fresh copy of the self-contained build may need a cold start in the guest.
    # Give the four samples their own deadline once the child has verified its parent.
    Wait-HiddenSignal 'collector-started' 30
    Wait-HiddenSignal 'ready' 10
    $tray.Refresh()
    if ($tray.MainWindowHandle -ne [IntPtr]::Zero) { throw 'Background launch showed the panel' }
    $duplicate=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
    if (-not $duplicate.WaitForExit(6000) -or $duplicate.ExitCode) { throw 'Second launch failed' }
    $duplicate.Dispose()
    [void](Find-PanelItem '网络名称与地址已隐藏')
    [void](Find-PanelItem '有线网络')
    [void](Find-PanelItem '2 KB/s')
    $chart=(Find-PanelItem 'TrafficReadout' -ById).Current.Name
    if ($chart -notmatch '2 KB/s' -or $chart -notmatch '1 KB/s') { throw 'Hidden data lost in chart' }
    (Find-PanelItem '查看连接记录').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    [void](Find-PanelItem '开始监测')
    [void](Find-PanelItem '链路恢复')
    [void](Find-PanelItem '2 MB')
    [void](Find-PanelItem '1 KB')
    (Find-PanelItem '服务').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    [void](Find-PanelItem '暂无 Clash 或移动热点变化')
    if ((Find-PanelItem '复制记录').Current.IsEnabled) { throw 'Empty filter allowed copying' }
    (Find-PanelItem '网络').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    [void](Find-PanelItem '链路恢复')
    (Find-PanelItem '重置流量').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    for ($attempt=0; $attempt -lt 40; $attempt++) {
        if ((Find-PanelItem 'TotalDown' -ById).Current.Name -eq '—' -and (Find-PanelItem 'TotalUp' -ById).Current.Name -eq '—') { break }
        Start-Sleep -Milliseconds 100
    }
    if ((Find-PanelItem '重置流量').Current.IsEnabled) { throw 'Counters failed to reset' }
    [void](Find-PanelItem '链路恢复')
} finally {
    if (-not $tray.HasExited) {
        & taskkill.exe /PID $tray.Id /T /F | Out-Null
        [void]$tray.WaitForExit(5000)
    }
    $tray.Dispose()
}
