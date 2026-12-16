#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
if (-not $env:NETCENTER_DATA_DIR -or $env:NETCENTER_OFFLINE -ne '1') { throw 'Isolated offline profile required' }
$exe = $env:NETCENTER_TEST_EXE
$settings = Join-Path $env:NETCENTER_DATA_DIR 'preferences.json'

function Find-Control([string]$Name, [switch]$ById) {
    $property = if ($ById) { [Windows.Automation.AutomationElement]::AutomationIdProperty }
                else { [Windows.Automation.AutomationElement]::NameProperty }
    $condition = [Windows.Automation.PropertyCondition]::new($property, $Name)
    for ($i=0; $i -lt 70; $i++) {
        $window = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $pidCondition)
        if ($window) {
            $element = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
            if ($element) { return $element }
        }
        Start-Sleep -Milliseconds 100
    }
    throw "Missing control: $Name"
}

function Invoke-Button([string]$Name) {
    (Find-Control $Name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Get-Switch([string]$Name) {
    return (Find-Control $Name -ById).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
}

function Get-ThemeChoice([string]$Name) {
    return (Find-Control $Name -ById).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
}

foreach ($attempt in 1,2,3) {
    $process = Start-Process -FilePath $exe -ArgumentList '--pin' -PassThru
    $pidCondition = [Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'NetCenter 网络中心'))
    try {
        if ($attempt -eq 1) {
            [void](Find-Control '离线预览')
            Invoke-Button '隐藏地址'
            [void](Find-Control '显示地址')
            Invoke-Button '偏好与诊断'
            if ((Get-Switch 'HideAddresses').Current.ToggleState -ne 'On') { throw 'Mask did not propagate to settings' }
            (Get-ThemeChoice 'DarkMode').Select()
            Invoke-Button '‹ 返回网络概览'
            Invoke-Button '偏好与诊断'
            if (-not (Get-ThemeChoice 'LightMode').Current.IsSelected) { throw 'Unsaved preview survived navigation' }
            (Get-ThemeChoice 'DarkMode').Select()
            (Get-Switch 'PauseProbes').Toggle()
            (Find-Control '2 秒').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
            Invoke-Button '保存偏好'
            [void](Find-Control '显示地址')
            $saved = Get-Content -LiteralPath $settings -Encoding UTF8 -Raw | ConvertFrom-Json
            if (-not ($saved.DarkMode -and $saved.HideAddresses -and $saved.PauseExternalProbes -and $saved.RefreshSeconds -eq 2)) {
                throw 'Settings were not saved'
            }
        } elseif ($attempt -eq 2) {
            [void](Find-Control '显示地址')
            [void](Find-Control '每 2 秒更新  ·  门户探测间隔 10 秒')
            Invoke-Button '偏好与诊断'
            if (-not (Get-ThemeChoice 'DarkMode').Current.IsSelected) { throw 'Theme lost on restart' }
            if ((Get-Switch 'PauseProbes').Current.ToggleState -ne 'On') { throw 'Probe preference lost on restart' }
            Invoke-Button '‹ 返回网络概览'
            Invoke-Button '显示地址'
            [void](Find-Control '隐藏地址')
            [void](Find-Control '离线预览')
            # InvokePattern queues the click. Do not terminate the app before the file replacement.
            for ($i=0; $i -lt 50; $i++) {
                $current=Get-Content -LiteralPath $settings -Encoding UTF8 -Raw | ConvertFrom-Json
                if ($current.HideAddresses -eq $false) { break }
                Start-Sleep -Milliseconds 100
            }
            if ($current.HideAddresses -ne $false) { throw 'Unable to restore visible addresses' }
            Invoke-Button '偏好与诊断'
            (Get-ThemeChoice 'SystemMode').Select()
            Invoke-Button '保存偏好'
            [void](Find-Control '离线预览')
            $current=Get-Content -LiteralPath $settings -Encoding UTF8 -Raw | ConvertFrom-Json
            if (-not $current.FollowSystem -or -not $current.DarkMode) { throw 'System preference or fallback lost' }
        } else {
            [void](Find-Control '离线预览')
            Invoke-Button '偏好与诊断'
            if (-not (Get-ThemeChoice 'SystemMode').Current.IsSelected) { throw 'System mode lost on restart' }
            if ((Get-Switch 'PauseProbes').Current.ToggleState -ne 'On') { throw 'Appearance modified probe setting' }
        }
    } finally {
        if (-not $process.HasExited) {
            & taskkill.exe /PID $process.Id /T /F | Out-Null
            [void]$process.WaitForExit(5000)
        }
        $process.Dispose()
    }
}
Write-Output 'Settings UI checks passed'
