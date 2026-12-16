using System.Windows;
using System.Windows.Data;

namespace NetCenter;

public partial class MainWindow
{
    private ConnectionHistory? displayedHistory;

    private HistoryTopic? SelectedTopic =>
        NetworkFilter.IsSelected ? HistoryTopic.Network :
        PortalFilter.IsSelected ? HistoryTopic.Portal :
        ServicesFilter.IsSelected ? HistoryTopic.Services : null;

    private void InitializeHistory()
    {
        HistoryFilter.SelectionChanged += (_, _) => ApplyHistoryFilter();
        HistoryPage.IsVisibleChanged += (_, _) =>
        {
            if (!HistoryPage.IsVisible)
            {
                SetClearPrompt(false);
                displayedHistory = null;
                ReleaseHistoryView();
                return;
            }
            BindHistory(History);
            UpdateTotals();
        };
    }

    internal void BindHistory(ConnectionHistory source)
    {
        displayedHistory = source;
        ApplyHistoryFilter();
    }

    private void ReleaseHistoryView()
    {
        if (Events.ItemsSource is not ListCollectionView view) return;
        Events.ItemsSource = null;
        // The session outlives the page. Old views must stop observing new samples.
        view.DetachFromSourceCollection();
    }

    private void ApplyHistoryFilter()
    {
        SetClearPrompt(false);
        var topic = SelectedTopic;
        ClearEvents.Visibility = topic == null ? Visibility.Visible : Visibility.Collapsed;
        EmptyHistory.Text = topic == null ? "暂无记录，连接状态变化后会显示在这里。" :
            topic == HistoryTopic.Portal ? "暂无校园认证变化" :
            topic == HistoryTopic.Services ? "暂无 Clash 或移动热点变化" : "暂无网络变化";
        // Rebind the visible rows together, including their automation peers.
        if (displayedHistory != null)
        {
            ReleaseHistoryView();
            var view = new ListCollectionView(displayedHistory.Entries);
            if (topic != null) view.Filter = item => ((ConnectionEvent)item).Topic == topic;
            Events.ItemsSource = view;
        }
        HistoryList.ScrollToTop();
    }

    private void HistoryScrolled(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
    {
        if (e.OriginalSource != HistoryList) return;
        var showJump = e.VerticalOffset > 0 && Events.HasItems;
        NewestEvent.Visibility = showJump ? Visibility.Visible : Visibility.Collapsed;
        HistoryCount.Visibility = showJump ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowNewestEvent(object sender, RoutedEventArgs e)
    {
        HistoryList.ScrollToTop();
        HistoryList.Focus();
    }

    private void ShowHistory(object sender, RoutedEventArgs e)
    {
        Password.Clear();
        ShowPage(HistoryPage, ActivePage, true);
        HistoryList.ScrollToTop();
    }

    internal void UpdateTotals()
    {
        TotalDown.Text = Totals.Received;
        TotalUp.Text = Totals.Sent;
        ResetTotals.IsEnabled = Totals.HasData;
    }

    private void ClearTotals(object sender, RoutedEventArgs e)
    {
        Totals.Clear();
        UpdateTotals();
    }

    private void SetClearPrompt(bool show)
    {
        ClearPrompt.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        HistoryCommands.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        if (show) CancelClear.Focus();
    }

    private void RequestClearHistory(object sender, RoutedEventArgs e)
    {
        if (SelectedTopic == null && Events.HasItems) SetClearPrompt(true);
    }

    private void CancelClearHistory(object sender, RoutedEventArgs e)
    {
        SetClearPrompt(false);
        ClearEvents.Focus();
    }

    private void ClearHistory(object sender, RoutedEventArgs e)
    {
        if (SelectedTopic != null || !ClearPrompt.IsVisible) return;
        SetClearPrompt(false);
        History.Clear();
        HistoryFilter.Focus();
        if (latest != null) DataContext = new DashboardViewModel(latest, preferences.HideAddresses, History.ObservedOutage);
    }

    private void CopyHistory(object sender, RoutedEventArgs e)
    {
        if (!Events.HasItems) return;
        var rows = Events.Items.Cast<ConnectionEvent>().Select(entry => $"{entry.Time}  {entry.Title}  {entry.Detail}");
        CopyText(string.Join(Environment.NewLine, rows), $"已复制 {Events.Items.Count} 条连接记录");
    }

    private void CopyText(string text, string feedback)
    {
        if (demo != null) return;
        try
        {
            System.Windows.Clipboard.SetText(text);
            ShowFeedback(feedback);
        }
        catch (System.Runtime.InteropServices.ExternalException) { ShowFeedback("剪贴板正忙，请稍后重试"); }
    }
}
