#Requires -Version 5.1
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Assert-VmDesktop.ps1')
Add-Type -AssemblyName UIAutomationClient
if ($env:NETCENTER_INSTANCE_KEY -notlike 'scenario-*' -or $env:NETCENTER_OFFLINE -ne '1' -or -not $env:NETCENTER_DATA_DIR) { throw 'Expected isolated application' }
$exe=$env:NETCENTER_TEST_EXE
$phaseFile=Join-Path $env:NETCENTER_DATA_DIR 'phase'
function Find-ScenarioControl([string]$Name,[switch]$ById,[int]$TimeoutSeconds=10) {
    $property=if ($ById) { [Windows.Automation.AutomationElement]::AutomationIdProperty } else { [Windows.Automation.AutomationElement]::NameProperty }
    $condition=[Windows.Automation.PropertyCondition]::new($property,$Name)
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        if ($process.HasExited) { throw "Scenario exited before showing $Name" }
        $root=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$pidCondition)
        if ($root) {
            $item=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
            if ($item -and -not $item.Current.IsOffscreen) { return $item }
        }
        Start-Sleep -Milliseconds 100
    }
    $phase=[IO.File]::ReadAllText($phaseFile)
    throw "Scenario phase $phase after $TimeoutSeconds seconds, missing visible control: $Name"
}
function Invoke-ScenarioButton([string]$Name) {
    (Find-ScenarioControl $Name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Set-Scenario([int]$Number) {
    [IO.File]::WriteAllText($phaseFile,[string]$Number)
}
Set-Scenario 0
$process=Start-Process -FilePath $exe -ArgumentList '--pin' -PassThru
try {
    $pidCondition=[Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'NetCenter 网络中心'))
    [void](Find-ScenarioControl '网络名称与地址已隐藏' -TimeoutSeconds 30)
    [void](Find-ScenarioControl '正在获取 IP 地址')
    Invoke-ScenarioButton '网速小窗'
    [void](Find-ScenarioControl '等待地址')
    Set-Scenario 1
    [void](Find-ScenarioControl '待认证')
    Invoke-ScenarioButton '展开网络概览'
    [void](Find-ScenarioControl '需要校园网认证')
    Invoke-ScenarioButton '选择账号'
    [void](Find-ScenarioControl '还没有保存账号，请在下方添加')
    if ((Find-ScenarioControl '立即认证').Current.IsEnabled) {throw 'Empty selection can authenticate'}
    Invoke-ScenarioButton '‹ 返回网络概览'
    Set-Scenario 2
    [void](Find-ScenarioControl '网络已断开')
    [void](Find-ScenarioControl '本次监测到的断开时长')
    Invoke-ScenarioButton '网速小窗'
    $first=(Find-ScenarioControl 'MiniOutageValue' -ById).Current.Name
    Start-Sleep -Milliseconds 2150
    $later=(Find-ScenarioControl 'MiniOutageValue' -ById).Current.Name
    if ([TimeSpan]::Parse($later) -le [TimeSpan]::Parse($first)) { throw 'Outage timer did not run' }
    Set-Scenario 3
    [void](Find-ScenarioControl '2 KB/s')
    Invoke-ScenarioButton '展开网络概览'
    [void](Find-ScenarioControl 'Wi-Fi')
    [void](Find-ScenarioControl '网络名称与地址已隐藏')
    Invoke-ScenarioButton '查看连接记录'
    [void](Find-ScenarioControl '链路恢复')
    [void](Find-ScenarioControl '网络断开')
    $root=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$pidCondition)
    foreach ($node in $root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)) {
        if ($node.Current.Name -match 'private-fixture|192\.0\.2\.') { throw 'Private fixture in connection log' }
    }
    (Find-ScenarioControl 'PortalFilter' -ById).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    [void](Find-ScenarioControl '校园门户')
    Invoke-ScenarioButton '复制记录'
    [void](Find-ScenarioControl '已复制 1 条连接记录')
    $text=Get-Clipboard -Raw
    if ($text -notmatch '^\d\d-\d\d \d\d:\d\d:\d\d  校园门户  需要认证$') { throw 'Clipboard did not match filtered, redacted history' }
    (Find-ScenarioControl 'NetworkFilter' -ById).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    [void](Find-ScenarioControl '链路恢复')
    if (Test-Path -LiteralPath (Join-Path $env:NETCENTER_DATA_DIR 'accounts.json')) { throw 'Unexpected account store' }
    Invoke-ScenarioButton '‹ 返回网络概览'
    Invoke-ScenarioButton '网速小窗'
    Set-Scenario 4
    [void](Find-ScenarioControl '采集暂停，正在重试')
    Invoke-ScenarioButton '展开网络概览'
    [void](Find-ScenarioControl '暂时无法获取网络状态')
    Set-Scenario 3
    [void](Find-ScenarioControl 'Wi-Fi')
    Invoke-ScenarioButton '查看连接记录'
    [void](Find-ScenarioControl '采集恢复')
    [void](Find-ScenarioControl '采集暂停')
} finally {
    if (-not $process.HasExited) {
        & taskkill.exe /PID $process.Id /T /F | Out-Null
        [void]$process.WaitForExit(5000)
    }
    $process.Dispose()
}
