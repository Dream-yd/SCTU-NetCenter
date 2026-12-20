using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;

namespace NetCenter;

public partial class MainWindow
{
    private Preferences preferences = new();
    private NetworkSnapshot? latest;
    private CancellationTokenSource? collectorStop;
    private Task collectorTask = Task.CompletedTask;
    private string PreferenceFile => Path.Combine(paths.Data, "preferences.json");

    private async Task RestartCollector()
    {
        collectorStop?.Cancel();
        await collectorTask;
        collectorStop?.Dispose();
        if (exiting) return;
        collectorStop = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
        collectorTask = new CollectorClient(paths.Collector, preferences).ObserveAsync(Receive, Unavailable, collectorStop.Token);
    }

    private void ShowSettings(object sender, RoutedEventArgs e)
    {
        if (SettingsPage.Visibility == Visibility.Visible) { ShowDashboard(sender, e); return; }
        Password.Clear();
        (preferences.FollowSystem ? SystemMode : preferences.DarkMode ? DarkMode : LightMode).IsChecked = true;
        HideAddresses.IsChecked = preferences.HideAddresses;
        PauseProbes.IsChecked = preferences.PauseExternalProbes;
        AutoVpn.IsChecked = AutoVpnEnabled;
        KeepVpn.IsEnabled = vpnTarget != null;
        KeepVpn.IsChecked = KeepVpnEnabled;
        KeepVpn.ToolTip = vpnTarget == null ? "未配置本地 vpn-target.txt，暂不检查" :
            "仅校外使用。每 3 分钟检查一次指定校内主机的 TCP 3389 端口，不提交账号。";
        RefreshRate.SelectedIndex = preferences.RefreshSeconds switch { 1 => 1, 2 => 2, 5 => 3, _ => 0 };
        ShowPage(SettingsPage, ActivePage, true);
    }

    private async void ApplySettings(object sender, RoutedEventArgs e)
    {
        var next = new Preferences(HideAddresses.IsChecked == true, PauseProbes.IsChecked == true,
            RefreshRate.SelectedIndex switch { 1 => 1, 2 => 2, 3 => 5, _ => 0 },
            SystemMode.IsChecked == true ? preferences.DarkMode : DarkMode.IsChecked == true, SystemMode.IsChecked == true,
            AutoVpn.IsChecked == true, KeepVpn.IsEnabled ? KeepVpn.IsChecked == true : preferences.VpnKeepAlive);
        await SavePreferences(next);
    }

    private async void TogglePrivacy(object sender, RoutedEventArgs e) =>
        await SavePreferences(preferences with { HideAddresses = !preferences.HideAddresses });

    private async Task SavePreferences(Preferences next)
    {
        if (!SaveSettings.IsEnabled) return;
        SaveSettings.IsEnabled = false;
        try
        {
            if (demo != null)
            {
                ApplyAppearance(next);
                preferences = next;
                demo.Refresh(next.RefreshSeconds);
                ShowDashboard(this, new RoutedEventArgs());
                StatusText.Text = "离线演示 · 偏好仅在本次预览中生效";
                return;
            }
            next.Save(PreferenceFile);
            ApplyAppearance(next);
            var restart = next.PauseExternalProbes != preferences.PauseExternalProbes ||
                          next.RefreshSeconds != preferences.RefreshSeconds;
            if (restart || next.AutoStartVpn != preferences.AutoStartVpn || next.VpnKeepAlive != preferences.VpnKeepAlive)
                vpn.Reset();
            preferences = next;
            if (restart)
            {
                latest = null;
                DataContext = null;
                Traffic.Reset();
                await RestartCollector();
            }
            else if (latest != null) DataContext = new DashboardViewModel(latest, preferences.HideAddresses, History.ObservedOutage);
            ShowDashboard(this, new RoutedEventArgs());
            ShowFeedback(preferences.HideAddresses ? "已隐藏概览中的地址和网络名称" : "偏好设置已保存");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            StatusText.Text = "无法保存偏好，请检查数据目录权限。";
        }
        finally { SaveSettings.IsEnabled = true; }
    }

    private void CopyDiagnostics(object sender, RoutedEventArgs e)
    {
        if (latest == null) { StatusText.Text = "还没有可用的网络状态"; return; }
        CopyText(NetworkDiagnostics.Summary(latest), "已复制诊断摘要，不含账号、网络名称或 IP");
    }

    private void OpenNetworkSettings(object sender, RoutedEventArgs e) => OpenWindowsSettings("ms-settings:network-status");

    private void OpenWindowsSettings(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception) { StatusText.Text = "无法打开 Windows 网络设置"; }
    }
}
