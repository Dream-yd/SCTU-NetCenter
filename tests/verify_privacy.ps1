#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Assert-VmDesktop.ps1')
Add-Type -AssemblyName UIAutomationClient
$exe = $env:NETCENTER_TEST_EXE
if (-not $exe -or $env:NETCENTER_OFFLINE -ne '1' -or -not $env:NETCENTER_DATA_DIR -or
    -not $env:NETCENTER_INSTANCE_KEY) { throw 'An isolated offline profile is required' }

function Find-VisibleControl([string]$name, [int]$TimeoutSeconds=10) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        if ($process.HasExited) { throw "Original instance exited before showing $name" }
        $root = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$pidCondition)
        if ($root) {
            $control = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
            if ($control -and -not $control.Current.IsOffscreen) { return $control }
        }
        Start-Sleep -Milliseconds 100
    }
    throw "Expected control not visible: $name"
}

$process = Start-Process -FilePath $exe -ArgumentList '--pin' -PassThru
try {
    $pidCondition = [Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'NetCenter 网络中心'))
    [void](Find-VisibleControl '显示地址' 25)
    [void](Find-VisibleControl '网络名称与地址已隐藏')
    (Find-VisibleControl '校园网账号与认证').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    [void](Find-VisibleControl '保存账号')
    $window = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$pidCondition)
    $window.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
    # Tray windows have no taskbar button. MainWindowHandle can be zero even when visible.
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        Start-Sleep -Milliseconds 100
        $panel = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$pidCondition)
    } while ($panel -and -not $panel.Current.IsOffscreen -and $timer.Elapsed.TotalSeconds -lt 6)
    if ($process.HasExited -or ($panel -and -not $panel.Current.IsOffscreen)) { throw 'The test panel did not hide' }
    $duplicate = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
    try {
        if (-not $duplicate.WaitForExit(15000)) { throw 'Second launch did not exit within 15 seconds' }
        if ($duplicate.ExitCode -ne 0) { throw "Second launch returned $($duplicate.ExitCode)" }
    } finally {
        if (-not $duplicate.HasExited) { $duplicate.Kill(); [void]$duplicate.WaitForExit(5000) }
        $duplicate.Dispose()
    }
    [void](Find-VisibleControl '网络名称与地址已隐藏')
    [void](Find-VisibleControl '查看连接记录')
    (Find-VisibleControl '偏好与诊断').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $toggle = (Find-VisibleControl '暂停公网出口与 ChatGPT 探测').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    if ($toggle.Current.ToggleState -ne 'On') { throw 'Incomplete settings re-enabled probes' }
} finally {
    if (-not $process.HasExited) {
        & taskkill.exe /PID $process.Id /T /F | Out-Null
        [void]$process.WaitForExit(5000)
    }
    $process.Dispose()
}
