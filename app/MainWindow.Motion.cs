using System.Windows;
using System.Windows.Media.Animation;

namespace NetCenter;

public partial class MainWindow
{
    private bool hiding;
    private DateTime focusGuardUntil = DateTime.MinValue;
    private DateTime lastFocusHide = DateTime.MinValue;
    private int motionVersion;
    private double panelTop;

    // The popup moves as one surface; the collector continues independently.
    private void OpenPanel() => ShowPanel(false);

    private void ShowPanel(bool mini)
    {
        if (mini) ShowDashboard(this, new RoutedEventArgs());
        if (IsMini) SetMini(false);
        if (preferences.HideAddresses && (!IsVisible || hiding) && ActivePage == CampusPage)
            ShowDashboard(this, new RoutedEventArgs());
        var wasHiding = hiding && IsVisible;
        var currentTop = Top;
        var currentOpacity = Opacity;
        ++motionVersion;
        BeginAnimation(TopProperty, null);
        BeginAnimation(OpacityProperty, null);
        hiding = false;
        focusGuardUntil = DateTime.UtcNow.AddMilliseconds(600);
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, area.Right - Width - 12);
        var inset = TaskbarInset.Bottom(SystemParameters.PrimaryScreenHeight, area.Bottom, System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleY);
        Height = Math.Min(MaxHeight, Math.Max(260, area.Height - inset - 24));
        panelTop = Math.Max(area.Top, area.Bottom - inset - Height - 12);
        if (mini)
        {
            // Size and mask the window before showing a background instance.
            SetMini(true);
            Show();
            Activate();
            RestoreButton.Focus();
            return;
        }
        if (!SystemParameters.ClientAreaAnimation)
        {
            Top = panelTop; Opacity = 1; Show(); Activate(); return;
        }
        Top = wasHiding ? currentTop : panelTop + 18;
        Opacity = wasHiding ? currentOpacity : 0.05;
        Show(); WindowState = WindowState.Normal; Activate();
        Animate(TopProperty, Top, panelTop);
        Animate(OpacityProperty, Opacity, 1);
    }
    private void Animate(System.Windows.DependencyProperty property, double from, double to, EventHandler? completed = null)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        if (completed != null) animation.Completed += completed;
        BeginAnimation(property, animation);
    }
    private void HidePanel()
    {
        if (!IsVisible || hiding) return;
        Password.Clear();
        var currentTop = Top;
        var currentOpacity = Opacity;
        var version = ++motionVersion;
        BeginAnimation(TopProperty, null);
        BeginAnimation(OpacityProperty, null);
        Top = currentTop; Opacity = currentOpacity;
        hiding = true;
        if (!SystemParameters.ClientAreaAnimation)
        {
            Hide(); hiding = false; Opacity = 1; Top = panelTop; return;
        }
        Animate(TopProperty, currentTop, currentTop + 8);
        Animate(OpacityProperty, currentOpacity, 0.02, (_, _) =>
        {
            if (version != motionVersion) return;
            Hide();
            BeginAnimation(TopProperty, null);
            BeginAnimation(OpacityProperty, null);
            Top = panelTop; Opacity = 1; hiding = false;
        });
    }
    private void TogglePanel()
    {
        if (hiding && (DateTime.UtcNow - lastFocusHide).TotalMilliseconds < 300) return;
        if (IsMini || hiding || !IsVisible) OpenPanel(); else HidePanel();
    }
    private void HideClick(object sender, RoutedEventArgs e)
    {
        if (demo != null) Close();
        else HidePanel();
    }
    private FrameworkElement ActivePage => HistoryPage.Visibility == Visibility.Visible ? HistoryPage :
        SettingsPage.Visibility == Visibility.Visible ? SettingsPage :
        CampusPage.Visibility == Visibility.Visible ? CampusPage : DashboardPage;

    private void ShowDashboard(object sender, RoutedEventArgs e)
    {
        Password.Clear();
        ShowPage(DashboardPage, ActivePage, false);
    }
    // Keep the service rows in reach on 125% and 150% scaled laptop screens.
    private void FitDashboard(object sender, SizeChangedEventArgs e)
    {
        if (!e.HeightChanged || e.NewSize.Height <= 0) return;
        var compact = e.NewSize.Height < 526;
        SpeedCard.Padding = compact ? new Thickness(16, 10, 16, 10) : new Thickness(19, 15, 19, 14);
        LiveRates.Margin = new Thickness(0, compact ? 6 : 15, 0, 0);
        Traffic.Height = compact ? 37 : 59;
        NoticePanel.MinHeight = compact ? 61 : 83;
        ServicesHeading.Height = compact ? 36 : 44;
        OpenCampus.Height = OpenHotspot.Height = ProxyDetails.Height = compact ? 53 : 62;
        OpenBluetooth.Height = compact ? 49 : 58;
    }

    private void ToggleProxyDetails(object sender, RoutedEventArgs e)
    {
        var expanded = ProxyPanel.Visibility != Visibility.Visible;
        ProxyPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        ProxyArrow.Text = expanded ? "\uE70E" : "\uE70D";
        if (expanded) ProxyPanel.BringIntoView();
    }

    private void ShowCampus(object sender, RoutedEventArgs e) => ShowPage(CampusPage, ActivePage, true);
    private static void ShowPage(System.Windows.FrameworkElement target, System.Windows.FrameworkElement previous, bool forward)
    {
        if (target.Visibility == Visibility.Visible) return;
        previous.BeginAnimation(OpacityProperty, null);
        previous.Opacity = 1;
        previous.Visibility = Visibility.Collapsed;
        target.BeginAnimation(OpacityProperty, null);
        target.Opacity = 1;
        target.Visibility = Visibility.Visible;
        var translate = new System.Windows.Media.TranslateTransform();
        target.RenderTransform = translate;
        if (!SystemParameters.ClientAreaAnimation) return;
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(160);
        target.BeginAnimation(OpacityProperty, new DoubleAnimation(0.72, 1, duration) { EasingFunction = easing });
        translate.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new DoubleAnimation(forward ? 9 : -9, 0, duration) { EasingFunction = easing });
    }
}
