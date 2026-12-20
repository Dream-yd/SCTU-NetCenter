using System.IO;
using System.Net;
using System.Threading;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NetCenter;
using Forms = System.Windows.Forms;

internal static class DesktopChecks
{
    private sealed class Clock : TimeProvider
    {
        public long Seconds { get; set; }
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 15, 8, 30, 0, TimeSpan.Zero).AddSeconds(Seconds);
    }

    private static readonly NetworkSnapshot Sample = NetworkSnapshot.Parse("""
        {
          "Link":{"Sig":"fixture","Summary":"有线网络  ·  192.0.2.24","EthUp":true,"EthIp":"192.0.2.24",
                  "DefaultRoute":"以太网 → 192.0.2.1","CampusIps":["192.0.2.24"]},
          "Portal":{"Code":"authorized","Text":"已放行","Ms":8,"Severity":"ok"},
          "Session":{"SessionIp":"192.0.2.24"},
          "Hotspot":{"State":"On","Clients":2,"Desired":"On"},
          "Clash":{"Core":true,"Tun":false,"CampusGuard":"Locked"},
          "Gpt":{"Text":"TUN 未开"},"Egress":{"Direct":"203.0.113.42","Completed":true},
          "Speed":{"RxText":"3.8 MB/s","TxText":"426 KB/s"},"Overall":"ok"
        }
        """);

    [STAThread]
    private static void Main(string[] args)
    {
        var check = new System.Diagnostics.ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File",
                                         Path.Combine(AppContext.BaseDirectory, "Assert-VmDesktop.ps1") })
            check.ArgumentList.Add(argument);
        using var guard = System.Diagnostics.Process.Start(check) ?? throw new InvalidOperationException("Missing VM check");
        if (!guard.WaitForExit(30000) || guard.ExitCode != 0) throw new InvalidOperationException("Requires an unlocked Windows VM");
        CheckLayouts();
        Task.Run(CheckVpnAutomation).GetAwaiter().GetResult();
        CheckTraffic();
        CheckTransferTotals();
        CheckHistory();
        CheckCampusProtection();
        CheckState().GetAwaiter().GetResult();
        CheckRecovery().GetAwaiter().GetResult();
        var window = new MainWindow(preview: true);
        var model = new DashboardViewModel(Sample);
        window.DataContext = model;
        window.StatusText.Text = model.Cadence;
        var random = new Random(24);
        for (int i = 0; i < 60; i++)
        {
            var down = (0.9 + Math.Sin(i * 0.23) * 0.5 + random.NextDouble() * 0.8
                        + (i is > 19 and < 25 or > 40 and < 46 ? 1.6 : 0)) * 1048576;
            var up = (0.18 + random.NextDouble() * 0.32 + (i % 12 == 0 ? 0.5 : 0)) * 1048576;
            if (i == 59) { down = 3.8 * 1048576; up = 426 * 1024; }
            window.Traffic.Add(Sample with { Speed = new(null, null, down, up, new Clock { Seconds = i }.GetUtcNow()) });
        }
        var folder = args.FirstOrDefault();
        CheckTray(window, folder);
        const string vpn = "Sangfor SSL VPN CS Support System VNIC #2";
        Require(MainWindow.IsVpnAdapter(vpn, System.Net.NetworkInformation.OperationalStatus.Up) &&
            !MainWindow.IsVpnAdapter(vpn, System.Net.NetworkInformation.OperationalStatus.Down) &&
            !MainWindow.IsVpnAdapter("Ethernet", System.Net.NetworkInformation.OperationalStatus.Up),
            "VPN adapter classification failed");
        Require(!window.OpenVpn.IsEnabled, "Preview must not launch EasyConnect");
        window.VpnLabel.Text = "校园 VPN · 未找到客户端";
        Render(window, folder, "overview");
        Require(window.VpnLabel.ActualWidth >= window.VpnLabel.DesiredSize.Width &&
            window.ServicesHeading.ActualWidth >= window.ServicesHeading.DesiredSize.Width, "VPN shortcut clipped");
        Require(window.DashboardPage.ScrollableHeight == 0, "Dashboard does not fit");
        Require(window.PortalText.Text == "已放行" && window.SpeedDown.Text == "3.8 MB/s", "Bindings failed");
        Require(window.TrafficReadout.Text.Contains("60 次峰值") && window.TrafficReadout.Text.Contains("3.8 MB/s"), "Peak summary mismatch");
        window.Traffic.Inspect(window.Traffic.ActualWidth / 2);
        Render(window, folder, "inspection");
        Require(window.TrafficReadout.Text.StartsWith("08:30:29"), "Hover should show the observed sample time");
        window.Traffic.ToggleHold(window.Traffic.ActualWidth / 2);
        window.Traffic.Inspect(window.Traffic.ActualWidth);
        Require(window.Traffic.Readout.StartsWith("已固定  08:30:29"), "Mouse movement displaced held time");
        window.Traffic.ToggleHold(window.Traffic.ActualWidth);
        Require(window.Traffic.Readout.Contains("峰值"), "Second click did not release");
        window.Traffic.Inspect(-1);
        Require(window.Traffic.Navigate(System.Windows.Input.Key.Home), "Home key not handled");
        Require(window.Traffic.Readout.StartsWith("08:30:00"), "Oldest sample was not selected");
        window.Traffic.Navigate(System.Windows.Input.Key.Right);
        Require(window.Traffic.Readout.StartsWith("08:30:01"), "Arrow key did not move selection");
        window.Traffic.Navigate(System.Windows.Input.Key.End);
        Require(window.Traffic.Readout.Contains("峰值"), "End did not clear selection");
        CheckNotices(window, folder);
        window.DataContext = null;
        window.StatusText.Text = "采集中断，1 秒后重试。请检查采集脚本与配置。";
        window.SetSamplingPaused(true);
        Render(window, folder, "paused");
        Require(window.PausedCard.Visibility == Visibility.Visible && window.SamplingCard.Visibility == Visibility.Collapsed &&
                window.OverallText.Text == "暂停", "Interrupted data presented as a disconnection");
        window.SetMini(true);
        Render(window, folder, "mini-paused");
        Require(window.MiniPaused.Visibility == Visibility.Visible && window.MiniUpload.Visibility == Visibility.Collapsed &&
                window.MiniOutage.Visibility == Visibility.Collapsed, "Mini still reporting stale rates");
        window.SetMini(false);
        window.StatusText.Text = model.Cadence;
        window.SetSamplingPaused(false);
        window.DataContext = model;
        Render(window, null, "restored-overview");
        Require(window.OverallText.Text == "正常" && (string)window.MiniDot.Tag == "ok" &&
                window.MiniPaused.Visibility == Visibility.Collapsed, "Badges did not resume after interruption");
        var workArea = new Rect(0, 0, 1024, 768);
        Require(MainWindow.CanRestoreMini(new(200, 100), 296, 60, workArea) &&
                !MainWindow.CanRestoreMini(new(850, 100), 296, 60, workArea) &&
                !MainWindow.CanRestoreMini(new(double.NaN, 100), 296, 60, workArea), "Unsafe mini position");
        var width = window.Width;
        window.SetMini(true);
        Render(window, folder, "mini");
        Require(window.Width < 300 && window.Height <= 64 && window.MiniDown.Text == model.Down && window.MiniUp.Text == model.Up, "Mini readout failed");
        Require(window.FullPanel.Visibility == Visibility.Collapsed, "Address panel left visible in mini mode");
        window.SetMini(false);
        Require(window.Width == width && window.Height == window.MaxHeight, "Mini restore failed");
        window.ApplyTheme(true);
        Render(window, folder, "dark");
        Require(window.Background.ToString() == "#FF111726", "Dark palette not applied");
        window.ApplyTheme(false);
        Require(window.Background.ToString() == "#FFF5F7FC", "Light palette not restored");
        window.Height = 550;
        Render(window, folder, "small");
        Require(window.DashboardPage.ScrollableHeight == 0 && window.Traffic.Height < 59, "Small dashboard did not adapt");
        window.Height = window.MaxHeight;
        Render(window, null, "restored");
        Require(window.Traffic.Height == 59, "Graph stayed compact");
        window.CampusPage.Visibility = Visibility.Visible;
        window.DashboardPage.Visibility = Visibility.Collapsed;
        window.Accounts.ItemsSource = new Profile[] { new("学习账号", "demo01"), new("备用账号", "demo02") };
        window.DefaultAccount.Text = "自动认证账号：学习账号";
        Require(!window.AuthenticateAccount.IsEnabled && !window.RemoveAccount.IsEnabled, "Actions should require a selection");
        window.Accounts.SelectedIndex = 0;
        window.StopAutomatic.IsEnabled = true;
        Require(window.AuthenticateAccount.IsEnabled && window.RemoveAccount.IsEnabled, "Selected account actions disabled");
        Render(window, folder, "profiles");
        Require(window.CampusTitle.ActualWidth > 0 && window.CampusTitle.Visibility == Visibility.Visible, "Missing Campus title");
        Require(window.CampusPage.ScrollableHeight == 0, "Two profiles and editor should fit");
        window.CampusPage.ScrollToBottom();
        Render(window, null, "editor");
        Require(window.Password.ActualHeight > 0, "Password control not arranged");
        window.CampusPage.Visibility = Visibility.Collapsed;
        window.SettingsPage.Visibility = Visibility.Visible;
        window.RefreshRate.SelectedIndex = 2;
        window.HideAddresses.IsChecked = true;
        Render(window, folder, "settings");
        Require(window.SettingsTitle.ActualWidth > 0 && window.SettingsTitle.Visibility == Visibility.Visible, "Missing Settings title");
        Require(window.SettingsPage.ScrollableHeight == 0, "Settings do not fit");
        window.DarkMode.IsChecked = true;
        window.ApplyTheme(true);
        Render(window, folder, "settings-dark");
        window.LightMode.IsChecked = true;
        window.ApplyTheme(false);
        window.SettingsPage.Visibility = Visibility.Collapsed;
        window.HistoryPage.Visibility = Visibility.Visible;
        var clock = new Clock();
        var history = new ConnectionHistory(clock);
        window.BindHistory(history);
        history.Observe(Sample, false);
        clock.Seconds = 130;
        history.Observe(Offline, true);
        clock.Seconds += 23;
        history.Observe(Sample with { Portal = new("walled", "需要认证", 8, "warn") }, true);
        clock.Seconds += 6;
        history.Observe(Sample, false);
        window.Totals.Add(new(null, null, null, null, ReceivedBytes: 1349259264, SentBytes: 135843840));
        window.UpdateTotals();
        Render(window, folder, "history");
        Require(window.HistoryTitle.ActualWidth > 0 && window.HistoryTitle.Visibility == Visibility.Visible, "Missing history title");
        Require(window.Events.Items.Count == 5 && window.HistoryList.ScrollableHeight == 0, "History does not fit");
        window.ResetTotals.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(window.Events.Items.Count == 5 && window.TotalDown.Text == "—" && !window.ResetTotals.IsEnabled, "Reset changed history");
        var initialView = (System.Windows.Data.ListCollectionView)window.Events.ItemsSource;
        window.NetworkFilter.IsSelected = true;
        Require(initialView.SourceCollection == null, "Old history view still observes the session");
        Require(window.Events.Items.Count == 3 && window.Events.Items.Cast<ConnectionEvent>().All(e => e.Topic == HistoryTopic.Network),
                "Network filter included other topics");
        Require(window.ClearEvents.Visibility == Visibility.Collapsed, "Filtered view allowed clearing hidden history");
        window.PortalFilter.IsSelected = true;
        Render(window, folder, "history-portal");
        Require(window.Events.Items.Count == 2 && window.Events.Items.Cast<ConnectionEvent>().All(e => e.Topic == HistoryTopic.Portal),
                "Missing campus portal transition");
        window.ServicesFilter.IsSelected = true;
        Render(window, null, "history-empty");
        Require(!window.Events.HasItems && !window.CopyEvents.IsEnabled && window.EmptyHistory.Visibility == Visibility.Visible,
                "Empty service list was actionable");
        history.Observe(Sample with { Clash = new(true, true, "Locked") }, false);
        Render(window, null, "history-live");
        Require(window.Events.Items.Count == 1 && window.CopyEvents.IsEnabled &&
                ((ConnectionEvent)window.Events.Items[0]).Title == "Clash 状态变化", "Live service change was lost");
        window.BindHistory(history);
        Require(window.Events.Items.Count == 1, "Reopening lost the active filter");
        window.HistoryFilter.SelectedIndex = 0;
        Require(window.Events.Items.Count == 6 && window.ClearEvents.Visibility == Visibility.Visible, "All events did not return");
        CheckLongHistory(window, history, clock, folder);
        var masked = new DashboardViewModel(Sample, true);
        var diagnostic = NetworkDiagnostics.Summary(Sample);
        foreach (var value in new[] { "192.0.2.", "203.0.113.", "以太网", "fixture" })
        {
            Require(!JsonSerializer.Serialize(masked).Contains(value), "Private address in masked overview");
            Require(!diagnostic.Contains(value), "Private metadata in diagnostic summary");
        }
        CheckTrayNavigation();
        Console.WriteLine("Desktop checks passed");
    }

    private static readonly NetworkSnapshot Offline = Sample with
    {
        Link = new("offline", "private-fixture", false, false, null, null, null, []),
        Portal = new("offcampus", "private-fixture", -1, "idle"),
        Overall = "err"
    };

    private static void CheckCampusProtection()
    {
        var unconfirmed = Sample with { Clash = new(true, true, "OffCampus") };
        var conflict = Sample with { Clash = new(true, true, "Locked") };
        foreach (var snapshot in new[] { unconfirmed, conflict, Sample with { Clash = new(true, null, "Locked") },
                                         Sample with { Clash = new(false, false, "Locked") } })
        {
            var panel = new DashboardViewModel(snapshot);
            Require(panel.GuardSeverity == "warn" && panel.Severity == "warn" &&
                    panel.Notice?.Target == NoticeTarget.Diagnostics && !panel.Guard.Contains("已锁定") &&
                    !NetworkDiagnostics.Summary(snapshot).Contains("已锁定"), "Unverified campus guard reported safe");
        }
        Require(DashboardViewModel.TrayTip(unconfirmed).Contains("尚未确认") &&
                DashboardViewModel.TrayTip(conflict).Contains("冲突"), "Guard disagreement missing from tray");
        var paused = Sample with { Egress = new(null, null, true, false, CampusPaused: true) };
        Require(new DashboardViewModel(paused, true).Egress.Contains("暂停") &&
                NetworkDiagnostics.Summary(paused).Contains("校园保护期间暂停"), "Probe pause looked like a user setting");
        var history = new ConnectionHistory(new Clock());
        history.Observe(Sample, false);
        history.Observe(conflict, false);
        Require(history.Entries[0].Severity == "warn" && history.Entries[0].Detail.Contains("冲突"),
                "Guard conflict was lost in service history");

        var outside = Sample with
        {
            Link = Sample.Link with { CampusIps = [], EthIp = "198.51.100.2" },
            Portal = new("offcampus", "非校园网", -1, "idle"), Clash = new(true, true, "OffCampus")
        };
        Require(new DashboardViewModel(outside) is { GuardSeverity: "ok", Notice: null } &&
                NetworkDiagnostics.Protection(outside) == GuardStatus.OffCampus,
                "A prior campus login was treated as a physical campus link");
        Require(NetworkDiagnostics.Protection(Offline) == GuardStatus.NoLink &&
                NetworkDiagnostics.Protection(Sample) == GuardStatus.Locked,
                "Campus lock was not scoped to a connected physical link");
    }

    private static void CheckLongHistory(MainWindow window, ConnectionHistory history, Clock clock, string? folder)
    {
        for (var i = 0; i < 60; ++i)
        {
            clock.Seconds += i % 2 == 0 ? 125 : 18;
            history.Observe(i % 2 == 0 ? Offline : Sample, true);
        }
        Require(window.Events.Items.Count == 50, "Full list lost its bound");
        foreach (var height in new[] { 260d, 320d, window.MaxHeight })
        {
            window.Height = height;
            Render(window, null, "long-history");
            var filterTop = window.HistoryFilter.TranslatePoint(new Point(), window.HistoryPage).Y;
            var copyTop = window.CopyEvents.TranslatePoint(new Point(), window.HistoryPage).Y;
            window.HistoryList.ScrollToBottom();
            Render(window, height == 320 ? folder : null, "history-scrolled");
            Require(window.HistoryList.ViewportHeight >= 64 && window.HistoryList.VerticalOffset > 0 &&
                    window.NewestEvent.Visibility == Visibility.Visible && window.HistoryCount.Visibility == Visibility.Collapsed,
                    $"Missing history navigation at {height}");
            Require(window.HistoryFilter.TranslatePoint(new Point(), window.HistoryPage).Y == filterTop &&
                    window.CopyEvents.TranslatePoint(new Point(), window.HistoryPage).Y == copyTop,
                    "History actions moved with the timeline");
            window.NewestEvent.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Render(window, null, "jump-to-latest");
            Require(window.HistoryList.VerticalOffset == 0 && window.NewestEvent.Visibility == Visibility.Collapsed,
                    "Jump did not return to the latest record");
            window.HistoryList.ScrollToBottom();
            Render(window, null, "before-refilter");
            window.NetworkFilter.IsSelected = true;
            Render(window, null, "after-refilter");
            Require(window.HistoryList.VerticalOffset == 0 && window.Events.Items.Count > 0,
                    "New filter opened at an old scroll offset");
            window.HistoryFilter.SelectedIndex = 0;
        }
    }

    private static void CheckNotices(MainWindow window, string? folder)
    {
        var pending = Sample with { Portal = new("walled", "需要认证", 8, "warn"), Overall = "warn" };
        var waiting = pending with { Link = Sample.Link with { EthIp = null } };
        Require(ConnectionNotice.For(waiting)?.Target == NoticeTarget.Network, "Waiting for an address must precede portal status");
        Require(ConnectionNotice.For(Sample) == null, "Unexpected issue on a working link");
        Require(ConnectionNotice.For(Sample with { Portal = new("blocked", "test", 7, "err") })?.Target == NoticeTarget.Diagnostics, "External failure misdirected");
        Require(ConnectionNotice.For(Sample with { Hotspot = new("Off", "On", "manual", 0) }) == null, "Manual override should stay quiet");
        window.DataContext = new DashboardViewModel(pending);
        Render(window, folder, "pending");
        Require(window.DashboardPage.ScrollableHeight < 1 && window.NoticePanel.Visibility == Visibility.Visible &&
                window.NoticeAction.Content as string == "选择账号", "Campus action missing");
        Require(DashboardViewModel.TrayTip(pending).Contains("需要校园网认证") &&
                !DashboardViewModel.TrayTip(pending).Contains("192.0.2."), "Tray failed to give a private, specific reason");
        Require(DashboardViewModel.TrayTip(Offline) == "NetCenter · 网络已断开", "Tray reported stale offline rates");
        Require(DashboardViewModel.TrayTip(Sample with { Speed = new(new string('x', 90), "", 0, 0) }) == "NetCenter · 正常",
            "Oversized rate kept stale tooltip");
        window.SetMini(true);
        Render(window, folder, "mini-pending");
        Require(window.MiniReasonTile.Visibility == Visibility.Visible && window.MiniReason.Text == "待认证" &&
                window.MiniUp.Text == "426 KB/s", "Mini missed portal notice");
        window.DataContext = new DashboardViewModel(waiting with { Speed = new("1,023.9 MB/s", "1,023.2 MB/s", 0, 0) });
        Render(window, folder, "mini-waiting");
        Require(window.MiniReason.Text == "等待地址" && window.MiniDownload.ActualWidth >= 74 &&
                window.MiniUpload.ActualWidth >= 74, "Longer notice clipped mini rates");
        window.DataContext = new DashboardViewModel(pending);
        window.SetMini(false);
        window.ToggleNotice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        window.DataContext = new DashboardViewModel(pending with { Speed = null });
        Require(window.ChartArea.Visibility == Visibility.Visible, "New sample reset chart preference");
        window.DataContext = new DashboardViewModel(Offline with
        {
            Link = Offline.Link with { Summary = "暂无网络连接" }, Hotspot = new("Off", null, null, 0),
            Clash = new(true, false, "OffCampus")
        }, true, TimeSpan.FromSeconds(83));
        Render(window, folder, "disconnected");
        Require(window.OutageValue.Text == "00:01:23" && window.LiveRates.Visibility == Visibility.Collapsed &&
                window.ToggleNotice.Visibility == Visibility.Collapsed, "Offline panel should show duration instead of rates");
        window.SetMini(true);
        Render(window, folder, "mini-offline");
        Require(window.MiniOutage.Visibility == Visibility.Visible && window.MiniOutageValue.Text == "00:01:23" &&
                window.MiniUpload.Visibility == Visibility.Collapsed, "Mini outage timer missing");
        window.SetMini(false);
        Render(window, null, "back-to-outage");
        Require(window.NoticePanel.Visibility == Visibility.Visible && window.NoticeTitle.Text == "网络已断开" &&
                window.PortalText.Text == "等待连接" && window.SpeedDown.Text == "--", "Old status after disconnect");
    }

    private static void CheckTray(MainWindow window, string? folder)
    {
        var invoked = new List<TrayCommand>();
        using var menu = new TrayMenu(window, invoked.Add);
        var shortcuts = menu.Items.OfType<Forms.ToolStripMenuItem>().ToArray();
        Require(shortcuts.Take(3).Select(i => i.Text).SequenceEqual(["打开网络中心", "网速小窗", "连接记录"]),
            "Tray shortcuts are not first");
        var tools = shortcuts.Single(item => item.HasDropDown);
        var commands = tools.DropDownItems.OfType<Forms.ToolStripMenuItem>().ToArray();
        Require(tools.Text == "维护工具" && commands.Length == 4, "Maintenance actions must be grouped");
        foreach (var item in shortcuts.Where(i => i != tools).Concat(commands))
        {
            Require(item.AccessibleName == item.Text && !string.IsNullOrWhiteSpace(item.Text), "Unnamed menu item");
            item.PerformClick();
        }
        Require(invoked.Count == Enum.GetValues<TrayCommand>().Length &&
                invoked.Distinct().Count() == invoked.Count && invoked[1] == TrayCommand.Mini &&
                invoked[2] == TrayCommand.History, "Lost or duplicated tray command");
        foreach (var dark in new[] { false, true })
        {
            window.ApplyTheme(dark);
            menu.ApplyPalette(window);
            if (!Forms.SystemInformation.HighContrast)
                Require(menu.BackColor.GetBrightness() < 0.5 == dark && tools.DropDown.BackColor == menu.BackColor,
                    "Menu theme mismatch");
            foreach (var strip in new Forms.ToolStrip[] { menu, tools.DropDown })
            {
                strip.Size = strip.GetPreferredSize(System.Drawing.Size.Empty);
                strip.PerformLayout();
                Require(strip.Width > 100 && strip.Height > 80, "Menu layout collapsed");
                if (folder == null) continue;
                Directory.CreateDirectory(folder);
                using var bitmap = new System.Drawing.Bitmap(strip.Width, strip.Height);
                strip.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height));
                var name = strip == menu ? "tray" : "tools";
                if (dark) name += "-dark";
                bitmap.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        window.ApplyTheme(false);
    }

    private static void CheckTrayNavigation()
    {
        // Preview windows have no real tray, collector, backend or user profile.
        var panel = new MainWindow(preview: true) { DataContext = new DashboardViewModel(Sample, true) };
        using var menu = new TrayMenu(panel, command =>
        {
            if (command is not (TrayCommand.Mini or TrayCommand.Dashboard or TrayCommand.History or
                TrayCommand.Accounts or TrayCommand.Settings)) throw new Exception("Unexpected system action");
            panel.RunTrayCommand(command);
        });
        void Click(string label)
        {
            menu.Items.OfType<Forms.ToolStripMenuItem>().Single(item => item.Text == label).PerformClick();
            panel.UpdateLayout();
        }
        try
        {
            Click("网速小窗");
            Require(panel.IsVisible && panel.MiniPanel.IsVisible && !panel.FullPanel.IsVisible &&
                panel.Height == 60 && panel.Width == 296, "Direct mini launch failed");
            Click("连接记录");
            Require(panel.HistoryPage.IsVisible && !panel.MiniPanel.IsVisible, "Tray history opened wrong page");
            panel.History.Observe(Sample, false);
            panel.ClearEvents.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Require(panel.ClearPrompt.IsVisible && panel.Events.HasItems, "First click cleared the history");
            panel.NetworkFilter.IsSelected = true;
            Require(!panel.ClearPrompt.IsVisible && panel.Events.HasItems, "Switching filters did not cancel clear");
            panel.HistoryFilter.SelectedIndex = 0;
            panel.ClearEvents.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Click("偏好与诊断");
            Click("连接记录");
            Require(!panel.ClearPrompt.IsVisible && panel.Events.HasItems, "Reopening retained a pending clear");
            Click("偏好与诊断");
            Click("偏好与诊断");
            Require(panel.SettingsPage.IsVisible, "Repeated tray settings command toggled the page");
            panel.DarkMode.IsChecked = true;
            Require(panel.Background.ToString() == "#FF111726", "Dark choice did not preview immediately");
            panel.Hide();
            Require(panel.Background.ToString() == "#FFF5F7FC", "Hidden preview changed the active theme");
            Click("偏好与诊断");
            Require(panel.DarkMode.IsChecked == true && panel.Background.ToString() == "#FF111726",
                "Unsaved selection and preview lost sync on reopen");
            Click("校园网账号");
            Require(panel.Background.ToString() == "#FFF5F7FC", "Unsaved theme leaked into another page");
            Click("偏好与诊断");
            Require(panel.LightMode.IsChecked == true, "Re-entering settings did not restore saved choice");
            Click("校园网账号");
            Require(panel.CampusPage.IsVisible, "Tray accounts shortcut failed");
            panel.Hide();
            Click("网速小窗");
            Require(panel.MiniPanel.IsVisible && !panel.CampusPage.IsVisible, "Account page visible on mini reopen");
            Click("打开网络中心");
            Require(panel.DashboardPage.IsVisible && !panel.CampusPage.IsVisible, "Tray did not restore overview");
        }
        finally { panel.Close(); }
    }

    private static void CheckLayouts()
    {
        var cases = 0;
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            var window = new MainWindow(preview: true);
            VisualTreeHelper.SetRootDpi(window, new DpiScale(scale, scale));
            window.DataContext = new DashboardViewModel(Sample);
            window.Accounts.ItemsSource = new Profile[] { new("学习账号", "demo01"), new("备用账号", "demo02") };
            window.BindHistory(new ConnectionHistory(new Clock()));
            FrameworkElement[] pages = [window.DashboardPage, window.CampusPage, window.SettingsPage, window.HistoryPage];
            foreach (var dark in new[] { false, true })
            foreach (var height in new[] { 320d, 440d, 550d, window.MaxHeight })
            {
                window.Height = height;
                window.ApplyTheme(dark);
                foreach (var page in pages)
                {
                    foreach (var other in pages) other.Visibility = other == page ? Visibility.Visible : Visibility.Collapsed;
                    Render(window, null, "layout");
                    var scroll = page == window.HistoryPage ? window.HistoryList : (System.Windows.Controls.ScrollViewer)page;
                    scroll.ScrollToBottom();
                    Render(window, null, "scrolled");
                    var label = $"{page.Name} {scale}x {height} dark={dark}";
                    Require(scroll.ViewportHeight > 0 && scroll.ScrollableWidth < 1 &&
                            scroll.VerticalOffset >= scroll.ScrollableHeight - 1, $"Unreachable content on {label}");
                    Require(window.ClosePanel.ActualWidth >= 30 && window.StatusText.ActualWidth > 280, $"Clipped controls on {label}");
                    if (page == window.CampusPage) Require(window.Password.ActualWidth > 180, $"Clipped editor on {label}");
                    if (height == window.MaxHeight) Require(scroll.ScrollableHeight < 1, $"Unexpected scrolling on {label}: {scroll.ScrollableHeight}");
                    ++cases;
                }
            }
            window.Close();
        }
        Console.WriteLine($"{cases} WPF layouts passed");
    }

    private static void CheckTransferTotals()
    {
        var totals = new TransferTotals();
        Require(!totals.Add(null) && !totals.Add(Sample.Speed) && !totals.HasData, "Rates alone counted as bytes");
        Require(!totals.Add(new(null, null, 100, 200, ReceivedBytes: 100, SentBytes: -1)), "Partial counter accepted");
        Require(totals.Add(new(null, null, 100, 200, ReceivedBytes: 1024, SentBytes: 0)), "Valid counters ignored");
        Require(totals.Received == "1 KB" && totals.Sent == "0 B", "Wrong transfer units");
        totals.Add(new(null, null, null, null, ReceivedBytes: 1047552, SentBytes: 1024));
        Require(totals.Received == "1 MB" && totals.Sent == "1 KB", "Totals depend on sampling cadence");
        totals.Clear();
        Require(!totals.HasData && totals.Received == "—", "Transfer reset retained data");
    }

    private static async Task CheckVpnAutomation()
    {
        var folder = Directory.CreateTempSubdirectory("netcenter-vpn-");
        var file = Path.Combine(folder.FullName, "vpn-target.txt");
        var target = IPAddress.Parse("192.168.50.11");
        try
        {
            Require(VpnAutomation.ReadTarget(folder.FullName) == null, "Missing VPN target enabled probes");
            File.WriteAllText(file, target.ToString());
            Require(target.Equals(VpnAutomation.ReadTarget(folder.FullName)), "Private VPN target rejected");
            foreach (var invalid in new[] { "8.8.8.8", "172.32.0.1", "127.0.0.1", "10.1", "::1", "example.org" })
            {
                File.WriteAllText(file, invalid);
                Require(VpnAutomation.ReadTarget(folder.FullName) == null, "Unsafe VPN target accepted");
            }
        }
        finally { File.Delete(file); folder.Delete(); }

        var outside = Sample with
        {
            Link = Sample.Link with { CampusIps = [], EthIp = "198.51.100.2" },
            Portal = new("offcampus", "非校园网", -1, "idle"), Clash = new(true, true, "OffCampus")
        };
        var clock = new Clock();
        var vpn = new VpnAutomation(clock);
        var client = new VpnClientState(true, false, false, false);
        int reads = 0, launches = 0, probes = 0;
        TaskCompletionSource<bool>? deferred = null;
        CancellationToken probeToken = default;
        Task Observe(NetworkSnapshot snapshot, bool enabled = true) =>
            vpn.ObserveAsync(snapshot, enabled, enabled ? target : null,
                () => { reads++; return Task.FromResult(client); },
                () => { launches++; return true; },
                (address, token) =>
                {
                    Require(address.Equals(target), "Unexpected VPN target");
                    probes++;
                    probeToken = token;
                    return deferred?.Task ?? Task.FromResult(true);
                });

        foreach (var blocked in new[] { Sample, Offline, outside with { Overall = "idle" },
                     outside with { Link = outside.Link with { DefaultRoute = null } },
                     outside with { Link = outside.Link with { EthUp = false } },
                     outside with { Link = outside.Link with { CampusHint = true } },
                     outside with { Link = Sample.Link },
                     outside with { Clash = new(true, false, "Pending") } })
        {
            await Observe(blocked);
            clock.Seconds += 10;
            await Observe(blocked);
            Require(!VpnAutomation.OffCampus(blocked) && reads == 0, "VPN started on an unconfirmed network");
        }
        await Observe(outside);
        clock.Seconds += 4;
        await Observe(outside);
        Require(reads == 0, "VPN started before the network settled");
        clock.Seconds++;
        await Observe(outside);
        clock.Seconds += 5;
        await Observe(outside);
        Require(launches == 1 && reads == 2 && probes == 0, "VPN launch was missing or repeated");
        client = new(true, true, false, true);
        clock.Seconds += 5;
        await Observe(outside);
        client = new(true, true, true, false);
        clock.Seconds += 5;
        await Observe(outside);
        Require(probes == 0, "VPN probe ran without both service and adapter");
        client = new(true, true, true, true);
        clock.Seconds += 5;
        await Observe(outside);
        clock.Seconds += 175;
        await Observe(outside);
        Require(probes == 1 && launches == 1, "VPN probe fired early or relaunched a running client");
        clock.Seconds += 5;
        deferred = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = Observe(outside);
        Require(probes == 2 && !pending.IsCompleted, "VPN probe missed the three-minute interval");
        var next = outside with { Link = outside.Link with { Sig = "other-link" } };
        await Observe(next);
        Require(probeToken.IsCancellationRequested, "Link change left the old VPN probe running");
        var switched = vpn.Status;
        deferred.SetResult(false);
        await pending;
        Require(vpn.Status == switched, "Stale VPN probe overwrote the new link state");
        clock.Seconds += 5;
        deferred = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pending = Observe(next);
        Require(launches == 1 && probes == 3 && !pending.IsCompleted, "Running VPN client relaunched after link change");
        await Observe(next, false);
        Require(probeToken.IsCancellationRequested, "Disabling automation did not cancel the probe");
        deferred.SetResult(true);
        await pending;
        clock.Seconds += 185;
        await Observe(next, false);
        Require(probes == 3 && launches == 1 && vpn.Status == "自动操作暂停", "Disabled VPN automation ran");
    }

    private static void CheckTraffic()
    {
        var history = new TrafficHistory();
        Require(history.AgeAt(20, 120) == null, "Empty history should not have a selection");
        history.Add(new(null, null, 4096, 1024));
        Require(history.AgeAt(0, 120) == null && history.AgeAt(120, 120) == 0, "Partial graph mapping");
        history.Add(new(null, null, -1, null));
        Require(history[0].Down == null && history.Describe(0).Contains("暂无读数"), "Counter loss shown as zero");
        history.Add(new(null, null, 0, 0));
        Require(history.Describe(0).Contains("0 B/s"), "Zero rate shown as missing");
        for (var i = 1; i <= 60; i++) history.Add(new(null, null, i, 61 - i));
        Require(history.Count == 60 && history[59].Down == 1 && history[0].Down == 60, "Ring order");
        Require(history.Peak() == new TrafficHistory.Reading(60, 60), "Stale or coupled peak");
        Require(history.AgeAt(0, 350) == 59 && history.AgeAt(350, 350) == 0, "Graph endpoints");
        var fixedTime = new DateTimeOffset(2026, 12, 14, 23, 59, 56, TimeSpan.FromHours(8));
        var heldGraph = new TrafficGraph();
        heldGraph.Add(Sample with { Speed = new(null, null, 4096, 1024, fixedTime) });
        heldGraph.ToggleHold();
        heldGraph.Inspect(-1);
        heldGraph.Add(Sample with { Speed = new(null, null, 2048, 0, fixedTime.AddSeconds(7)) });
        Require(heldGraph.Readout.StartsWith("已固定  12-14 23:59:56") && heldGraph.Readout.Contains("4 KB/s"), "Held point drifted across midnight");
        heldGraph.Navigate(System.Windows.Input.Key.Right);
        Require(heldGraph.Readout.StartsWith("已固定  00:00:03"), "Held point did not follow keyboard");
        for (var i = 0; i < 60; i++) heldGraph.Add(Sample with { Speed = new(null, null, 1024, 4096) });
        Require(heldGraph.Readout.Contains("峰值") && !heldGraph.Readout.Contains("已固定"), "Expired point was reused");
        var graph = new TrafficGraph();
        for (var i = 0; i < 120; i++) graph.Add(Sample with { Speed = new(null, null, 1024, 2048) }, false);
        Require(graph.Readout == "等待网速采样", "Hidden graph invalidated its caption");
        graph.Refresh();
        Require(graph.Readout.Contains("60 次峰值") && graph.Readout.Contains("2 KB/s"), "Hidden samples lost");
        graph.Add(Offline);
        Require(graph.Readout == "暂无有效网速读数", "Old peak shown on a new link");
        graph.Reset();
        Require(graph.Readout == "等待网速采样", "Stale graph after interruption");
    }

    private static void CheckHistory()
    {
        var clock = new Clock();
        var history = new ConnectionHistory(clock);
        for (int i = 0; i < 86400; ++i) history.Observe(Sample, false);
        Require(history.Entries.Count == 1, "Steady state flooded history");
        var services = new ConnectionHistory(clock);
        services.Observe(Sample, false);
        services.Observe(Sample with { Clash = new(false, false, "Locked") }, false);
        Require(services.Entries.Count == 2 && services.Entries[0].Topic == HistoryTopic.Services &&
                services.Entries[0].Detail.Contains("内核未运行"), "Clash core-only transition was lost");
        services.Observe(Sample with { Clash = null }, false);
        var missing = NetworkSnapshot.Parse("""{"Link":{"Sig":"fixture"},"Portal":{"Code":"offcampus"},"Clash":{},"Overall":"idle"}""");
        services.Observe(Sample with { Clash = missing.Clash }, false);
        Require(new DashboardViewModel(missing).Clash.Contains("无法获取") &&
                !NetworkDiagnostics.Summary(missing).Contains("未运行"), "An empty service snapshot looked like a stopped core");
        Require(services.Entries.Count == 3 && services.Entries[0].Detail.Contains("无法获取"),
                "Missing service observation was reported as a stopped core");
        history.Observe(Offline, true);
        clock.Seconds = 80;
        Require(history.ObservedOutage == TimeSpan.FromSeconds(80), "Live outage timer incorrect");
        history.Observe(Sample, true);
        Require(history.ObservedOutage == null, "Outage timer survived recovery");
        Require(history.Entries.Any(e => e.Title == "链路恢复" && e.Detail.Contains("1 分 20 秒")), "Outage duration lost");
        history.Observe(Offline, true);
        history.Observe(Sample, true);
        Require(history.Entries.First(e => e.Title == "链路恢复").Detail.Contains("不足 1 秒"),
                "A short outage was reported as zero");
        history.Interrupt();
        history.Interrupt();
        Require(history.Entries.Count(e => e.Title == "采集暂停") == 1, "Collector retry duplicated events");
        history.Observe(Offline, false);
        Require(history.Entries[0].Title == "采集恢复", "Collector outage reported as a link change");
        clock.Seconds += 123;
        history.Clear();
        Require(history.ObservedOutage == TimeSpan.Zero, "Clearing history kept previous outage time");
        history.Observe(Offline, false);
        Require(history.Entries.Count == 0, "Clear should preserve the current baseline");
        for (int i = 0; i < 1000; i++)
        {
            history.Observe(Sample with { Portal = new(i % 2 == 0 ? "walled" : "private-fixture", "private-fixture", 1, "private-fixture") }, true);
        }
        Require(history.Entries.Count == 50, "History is not bounded");
        var events = JsonSerializer.Serialize(history.Entries);
        foreach (var field in new[] { "192.0.2.", "203.0.113.", "fixture" })
            Require(!events.Contains(field), "Raw snapshot value retained in connection history");
    }

    private static async Task CheckState()
    {
        foreach (var invalid in new[] { "null", "{}", """{"Link":{},"Portal":{},"Overall":"unknown"}""" })
        {
            try { NetworkSnapshot.Parse(invalid); throw new Exception("Invalid snapshot accepted"); }
            catch (JsonException) { }
        }
        try
        {
            NetworkSnapshot.Parse("""{"Link":{"Sig":"s"},"Portal":{"Code":"x"},"Overall":"ok","Speed":{"Rx":1e999}}""");
            throw new Exception("Non-finite speed accepted");
        }
        catch (JsonException) { }
        var reply = new AccountReply(true, "sensitive-response", 0, null, null);
        Require(!reply.AuthenticationStatus.Contains("sensitive-response"), "Raw portal response in status bar");
        var clock = new Clock();
        var auth = new AutomaticSignIn(clock);
        var walled = Sample with { Portal = new("walled", "未认证", 8, "warn") };
        var calls = 0;
        var reports = new List<string>();
        Task<AccountReply> Attempt() { calls++; return Task.FromResult(new AccountReply(false, "busy", 4, null, null)); }
        Task Observe(NetworkSnapshot state, bool enabled = true) => auth.ObserveAsync(state, enabled, Attempt, reports.Add);
        await Observe(Sample);
        await Observe(walled, false);
        Require(calls == 0, "Authentication without a default or on an authorized network");
        await Observe(walled);
        clock.Seconds = 119;
        await Observe(walled);
        Require(calls == 1, "Retry was too early");
        clock.Seconds++;
        await Observe(walled);
        Require(calls == 2, "Retry did not resume");
        var pending = new TaskCompletionSource<AccountReply>();
        auth.Reset();
        var old = auth.ObserveAsync(walled, true, () => pending.Task, reports.Add);
        auth.Reset();
        await Observe(walled);
        Require(calls == 2, "Overlapping sign-in");
        pending.SetResult(new(false, "stale", 1, null, null));
        await old;
        await Observe(walled);
        Require(calls == 3 && !reports.Any(x => x.Contains("stale")), "Old result replaced edited profile");
        auth.Reset();
        await auth.ObserveAsync(walled, true, () => Task.FromResult(new AccountReply(false, "failed", 1, null, null)), reports.Add);
        clock.Seconds = 600;
        await Observe(walled);
        Require(calls == 3, "Repeated a terminal failure");
        await Observe(walled with { Link = walled.Link with { Sig = "other" } });
        Require(calls == 4, "Link transition did not clear the failure");
    }

    private static async Task CheckRecovery()
    {
        var directory = Directory.CreateTempSubdirectory("netcenter-restart-");
        var script = Path.Combine(directory.FullName, "simulated.ps1");
        var settingsFile = Path.Combine(directory.FullName, "preferences.json");
        try
        {
            var preferences = new Preferences(true, true, 5, true);
            preferences.Save(settingsFile);
            Require(Preferences.Load(settingsFile) == preferences, "Settings did not round-trip");
            var follow = preferences with { FollowSystem = true };
            follow.Save(settingsFile);
            Require(Preferences.Load(settingsFile) == follow && follow.UseDarkPalette(true) &&
                !follow.UseDarkPalette(false) && follow.UseDarkPalette(null), "Invalid system theme resolution");
            File.WriteAllText(settingsFile, """{"HideAddresses":false,"PauseExternalProbes":true,"DarkMode":true}""");
            var legacy = Preferences.Load(settingsFile);
            Require(!legacy.FollowSystem && legacy.UseDarkPalette(false) && legacy.PauseExternalProbes,
                "Older preferences were silently switched to system mode");
            File.WriteAllText(settingsFile, """{"RefreshSeconds":2}""");
            try { Preferences.Load(settingsFile); throw new Exception("Incomplete privacy settings accepted"); }
            catch (InvalidDataException) { }
            File.WriteAllText(settingsFile, """{"HideAddresses":true,"PauseExternalProbes":true,"RefreshSeconds":-1}""");
            try { Preferences.Load(settingsFile); throw new Exception("Invalid cadence accepted"); }
            catch (InvalidDataException) { }
            var lines = """
                [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
                if ($env:NETCENTER_PAUSE_EXTERNAL -ne '1' -or $env:NETCENTER_REFRESH_SECONDS -ne '5') { exit 8 }
                $marker = Join-Path $PSScriptRoot 'restarted'
                if (-not (Test-Path -LiteralPath $marker)) {
                    [IO.File]::WriteAllText($marker, 'first')
                    Write-Output 'malformed', '{}', 'null'
                    Start-Sleep -Seconds 30
                }
                Write-Output 'ignore this line'
                Write-Output '{"Link":{"Sig":"fixture"},"Portal":{"Code":"offcampus"},"Overall":"idle"}'
                Start-Sleep -Seconds 30
                """;
            await File.WriteAllTextAsync(script, lines);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var reset = 0;
            var received = 0;
            await new CollectorClient(script, preferences).ObserveAsync(
                state => { received++; stop.Cancel(); }, _ => reset++, stop.Token);
            Require(reset == 1 && received == 1, "Collector did not recover from malformed output");
        }
        finally
        {
            foreach (var file in directory.GetFiles()) file.Delete();
            directory.Delete();
        }
    }

    private static void Render(MainWindow window, string? folder, string name)
    {
        var root = (FrameworkElement)window.Content;
        var size = new Size(window.Width, window.Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        if (folder == null) return;
        Directory.CreateDirectory(folder);
        var bitmap = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(output);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
