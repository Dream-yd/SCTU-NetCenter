#Requires -Version 5.1
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
$exe=$env:NETCENTER_TEST_EXE
if (-not $exe -or -not $env:NETCENTER_DATA_DIR -or -not $env:NETCENTER_INSTANCE_KEY) { throw 'Isolated test required' }
$process=Start-Process -FilePath $exe -ArgumentList '--demo' -PassThru
function Get-DemoControl([string]$label) {
    $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$label)
    for ($i=0; $i -lt 50; $i++) {
        $root=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$script:condition)
        $element=if ($root) { $root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition) }
        if ($element) { return $element }
        Start-Sleep -Milliseconds 100
    }
    throw "Missing demo control $label during $phase"
}
function Invoke-DemoControl([string]$label) {
    (Get-DemoControl $label).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
try {
    $condition=[Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'NetCenter 离线预览'))
    for ($i=0; $i -lt 60; $i++) {
        $window=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
        if ($window) { break }
        Start-Sleep -Milliseconds 100
    }
    if (-not $window -or $window.Current.Name -ne 'NetCenter 离线预览') { throw 'Demo did not start' }
    $phase="initial"
    [void](Get-DemoControl '隐藏地址')
    $phase="interactive"
    $readoutCondition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'TrafficReadout')
    # The privacy fallback is present before Loaded initializes the demo series.
    # Wait for the graph's own readiness signal, including on a cold start.
    $ready=$false
    for ($i=0; $i -lt 50; $i++) {
        $window=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
        $graphText=if ($window) { $window.FindFirst([Windows.Automation.TreeScope]::Descendants,$readoutCondition) }
        if ($graphText -and $graphText.Current.Name -match '60 次峰值|\d{2}:\d{2}:\d{2}') { $ready=$true; break }
        if ($process.HasExited) { throw 'Demo closed while initializing the graph' }
        Start-Sleep -Milliseconds 100
    }
    if (-not $ready) { throw 'Missing graph samples in demo' }
    $children=@(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id)")
    if ($children.Count) { throw 'Demo unexpectedly started a child process' }
    foreach ($name in '热点设置','蓝牙音频') {
        if ((Get-DemoControl $name).Current.IsEnabled) { throw 'Device action enabled in demo' }
    }
    $fullSize=$window.Current.BoundingRectangle
    Invoke-DemoControl '网速小窗'
    [void](Get-DemoControl '↓ 演示下载')
    $window=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
    $miniSize=$window.Current.BoundingRectangle
    if ($miniSize.Height -gt $fullSize.Height / 3 -or $miniSize.Width -ge $fullSize.Width) { throw 'Mini window did not resize' }
    Invoke-DemoControl '展开网络概览'
    [void](Get-DemoControl '隐藏地址')
    Invoke-DemoControl 'Clash 连接详情'
    [void](Get-DemoControl 'ChatGPT TUN 未开')
    Invoke-DemoControl 'Clash 连接详情'
    Invoke-DemoControl '查看连接记录'
    [void](Get-DemoControl '开始监测')
    if ((Get-DemoControl '复制记录').Current.IsEnabled) { throw 'Demo enabled clipboard writes' }
    if (-not (Get-DemoControl '重置流量').Current.IsEnabled) { throw 'Missing simulated transfer totals' }
    Invoke-DemoControl '清空记录'
    Invoke-DemoControl '取消'
    [void](Get-DemoControl '开始监测')
    Invoke-DemoControl '清空记录'
    Invoke-DemoControl '确认清空'
    [void](Get-DemoControl '暂无记录，连接状态变化后会显示在这里。')
    if (-not (Get-DemoControl '重置流量').Current.IsEnabled) { throw 'History clear reset simulated totals' }
    Invoke-DemoControl '‹ 返回网络概览'
    Invoke-DemoControl '校园网账号与认证'
    foreach ($name in '立即认证','新增账号','保存账号','设为自动认证账号','删除') {
        if ((Get-DemoControl $name).Current.IsEnabled) { throw 'Profile action enabled in demo' }
    }
    $phase='return'
    Invoke-DemoControl '‹ 返回网络概览'
    Invoke-DemoControl '隐藏地址'
    [void](Get-DemoControl '显示地址')
    Invoke-DemoControl '偏好与诊断'
    if ((Get-DemoControl '复制诊断摘要').Current.IsEnabled) { throw 'Simulated diagnostic could be confused with a real one' }
    Invoke-DemoControl '保存偏好'
    Invoke-DemoControl '切换场景'
    [void](Get-DemoControl '需要校园网认证')
    Invoke-DemoControl '网速小窗'
    [void](Get-DemoControl '待认证')
    [void](Get-DemoControl '1 KB/s')
    Invoke-DemoControl '展开网络概览'
    Invoke-DemoControl '查看曲线'
    [void](Get-DemoControl '查看提示')
    Invoke-DemoControl '查看提示'
    Invoke-DemoControl '选择账号'
    if ((Get-DemoControl '立即认证').Current.IsEnabled) { throw 'Scenario enabled real authentication' }
    Invoke-DemoControl '‹ 返回网络概览'
    Invoke-DemoControl '切换场景'
    [void](Get-DemoControl '网络已断开')
    if ((Get-DemoControl '网络设置').Current.IsEnabled) { throw 'Scenario enabled real settings' }
    Invoke-DemoControl '网速小窗'
    [void](Get-DemoControl '模拟断网')
    Invoke-DemoControl '展开网络概览'
    [void](Get-DemoControl '本次监测到的断开时长')
    Invoke-DemoControl '切换场景'
    [void](Get-DemoControl '模拟数据 · 校外 Wi-Fi')
    Invoke-DemoControl '切换场景'
    [void](Get-DemoControl '模拟数据 · 校园网已放行')
    Invoke-DemoControl '查看连接记录'
    [void](Get-DemoControl '链路恢复')
    Invoke-DemoControl '退出'
    if (-not $process.WaitForExit(5000) -or $process.ExitCode -ne 0) { throw 'Demo did not exit cleanly' }
} finally {
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
    $process.Dispose()
}
