using System.Windows;

namespace NetCenter;

public partial class MainWindow
{
    private ConnectionNotice? currentNotice;
    private bool preferGraph;
    private bool disconnected;

    private void UpdateNotice(object sender, DependencyPropertyChangedEventArgs e)
    {
        var model = e.NewValue as DashboardViewModel;
        var next = model?.Notice;
        var offline = model?.Disconnected == true;
        if (next == currentNotice && disconnected == offline) return;
        disconnected = offline;
        currentNotice = next;
        preferGraph = false;
        PresentNotice();
    }

    private void SwitchReadout(object sender, RoutedEventArgs e)
    {
        preferGraph = !preferGraph;
        PresentNotice();
    }

    internal void SetSamplingPaused(bool paused)
    {
        if (interrupted == paused) return;
        interrupted = paused;
        PausedCard.Visibility = MiniPaused.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        SamplingCard.Visibility = paused ? Visibility.Collapsed : Visibility.Visible;
        // Keep the normal bindings intact while the next valid snapshot is pending.
        OverallText.SetCurrentValue(System.Windows.Controls.TextBlock.TextProperty, paused ? "暂停" : "检测中");
        foreach (var badge in new FrameworkElement[] { OverallText, OverallDot, MiniDot })
            badge.SetCurrentValue(TagProperty, paused ? "warn" : "idle");
        PresentNotice();
    }

    private void PresentNotice()
    {
        bool showNotice = currentNotice != null && !preferGraph;
        bool compactNotice = currentNotice != null && !disconnected && !interrupted;
        MiniReasonTile.Visibility = compactNotice ? Visibility.Visible : Visibility.Collapsed;
        MiniDot.Visibility = compactNotice ? Visibility.Collapsed : Visibility.Visible;
        ChartArea.Visibility = showNotice ? Visibility.Collapsed : Visibility.Visible;
        NoticePanel.Visibility = showNotice ? Visibility.Visible : Visibility.Collapsed;
        MiniDownload.Visibility = MiniUpload.Visibility = LiveRates.Visibility = interrupted || disconnected ? Visibility.Collapsed : Visibility.Visible;
        MiniOutage.Visibility = OutageRow.Visibility = !interrupted && disconnected ? Visibility.Visible : Visibility.Collapsed;
        ToggleNotice.Visibility = currentNotice == null || disconnected ? Visibility.Collapsed : Visibility.Visible;
        ToggleNotice.Content = showNotice ? "查看曲线" : "查看提示";
        NoticeAction.IsEnabled = demo == null || currentNotice?.Target is NoticeTarget.Accounts or NoticeTarget.Diagnostics;
    }

    private void FollowNotice(object sender, RoutedEventArgs e)
    {
        switch (currentNotice?.Target)
        {
            case NoticeTarget.Accounts: ShowCampus(sender, e); break;
            case NoticeTarget.Diagnostics: ShowSettings(sender, e); break;
            case NoticeTarget.Network when demo == null: OpenNetworkSettings(sender, e); break;
            case NoticeTarget.Hotspot when demo == null: HotspotClick(sender, e); break;
        }
    }

    private void NextDemo(object sender, RoutedEventArgs e)
    {
        if (demo == null) return;
        ShowDashboard(sender, e);
        DashboardPage.ScrollToTop();
        StatusText.Text = "模拟数据 · " + demo.NextScenario();
    }
}
