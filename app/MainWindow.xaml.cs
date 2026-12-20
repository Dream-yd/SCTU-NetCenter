using System.IO;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace NetCenter;

public partial class MainWindow : Window
{
    private readonly Forms.NotifyIcon tray = new();
    private readonly RuntimePaths paths = RuntimePaths.Resolve(AppContext.BaseDirectory);
    private readonly CancellationTokenSource shutdown = new();
    private System.Drawing.Icon? customIcon;
    private string? iconState;
    private bool exiting;
    private bool interrupted;
    private bool initialized;
    private readonly System.Windows.Threading.DispatcherTimer feedbackTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private string? recentFeedback;
    private readonly DemoSession? demo;
    internal TransferTotals Totals { get; } = new();
    internal ConnectionHistory History { get; } = new(TimeProvider.System);

    public MainWindow() : this(false) { }

    internal MainWindow(bool preview)
    {
        InitializeComponent();
        fullWidth = Width;
        InitializeAppearance(preview);
        DataContextChanged += UpdateNotice;
        PrivacyToggle.IsEnabled = false;
        DataContextChanged += (_, e) => PrivacyToggle.IsEnabled = e.NewValue is DashboardViewModel;
        PreviewKeyDown += PanelShortcut;
        feedbackTimer.Tick += (_, _) =>
        {
            feedbackTimer.Stop();
            if (latest != null && StatusText.Text == recentFeedback)
                StatusText.Text = DashboardViewModel.SamplingLabel(latest);
            recentFeedback = null;
        };
        InitializeHistory();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && latest != null)
                DataContext = new DashboardViewModel(latest, preferences.HideAddresses, History.ObservedOutage);
        };
        accounts = new AccountClient(paths, shutdown.Token);
        if (preview) return;
        if (((App)System.Windows.Application.Current).Demo)
        {
            demo = new DemoSession(Receive);
            Title = "NetCenter 离线预览";
            Brand.Text = "NetCenter · 演示";
            Brand.FontSize = 17;
            DemoSwitch.Visibility = Visibility.Visible;
            MiniDownloadLabel.Text = "↓ 演示下载";
            MiniOutageLabel.Text = "模拟断网";
            MiniClose.ToolTip = "退出演示 (Esc)";
            System.Windows.Automation.AutomationProperties.SetName(MiniClose, "退出演示小窗");
            PinPanel.IsChecked = true;
            PinPanel.IsEnabled = false;
            ClosePanel.ToolTip = "退出演示 (Esc)";
            System.Windows.Automation.AutomationProperties.SetName(ClosePanel, "退出");
            OpenHotspot.IsEnabled = OpenBluetooth.IsEnabled = NetworkSettings.IsEnabled = false;
            ProfileCommands.IsEnabled = Editor.IsEnabled = CopySummary.IsEnabled = false;
            CopyEvents.IsEnabled = false;
            CopyEvents.ToolTip = "离线演示不会写入剪贴板";
            System.Windows.Controls.ToolTipService.SetShowOnDisabled(CopyEvents, true);
            Accounts.ItemsSource = new Profile[] { new("学习账号", "demo01"), new("备用账号", "demo02") };
            DefaultAccount.Text = "自动认证账号：学习账号";
            StatusText.Text = "模拟数据 · 不修改账号和设备";
            Loaded += Start;
            Closed += (_, _) => { demo.Stop(); tray.Dispose(); shutdown.Dispose(); };
            KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
            return;
        }
        OpenVpn.IsEnabled = Environment.GetEnvironmentVariable("NETCENTER_OFFLINE") != "1";
        OpenVpn.IsVisibleChanged += (_, _) => RefreshVpn();
        PinPanel.IsChecked = Environment.GetCommandLineArgs().Contains("--pin", StringComparer.OrdinalIgnoreCase);
        SetIcon("idle");
        tray.Text = "NetCenter 网络中心";
        tray.Visible = true;
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Dispatcher.Invoke(TogglePanel); };
        tray.ContextMenuStrip = new TrayMenu(this, action => Dispatcher.Invoke(() => RunTrayCommand(action)));
        Closing += (_, e) =>
        {
            if (!exiting) { e.Cancel = true; HidePanel(); return; }
            vpn.Reset();
            shutdown.Cancel();
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            customIcon?.Dispose();
        };
        Loaded += Start;
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) HidePanel(); };
        Deactivated += (_, _) =>
        {
            if (!IsMini && PinPanel.IsChecked != true && !modalOpen && IsVisible && !hiding && DateTime.UtcNow >= focusGuardUntil)
            {
                lastFocusHide = DateTime.UtcNow;
                HidePanel();
            }
        };

    }

    private async void Start(object sender, RoutedEventArgs args)
    {
        if (initialized) return;
        initialized = true;
        var app = (App)System.Windows.Application.Current;
        app.ListenForLaunch(() => { if (!exiting) OpenPanel(); });
        if (app.StartHidden) Hide();
        else OpenPanel();
        if (demo != null) { demo.Start(); return; }
        try
        {
            paths.ConfigureChildren();
            if (OpenVpn.IsEnabled) vpnTarget = VpnAutomation.ReadTarget(paths.Data);
            try { preferences = Preferences.Load(PreferenceFile); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                preferences = new(HideAddresses: true, PauseExternalProbes: true, AutoStartVpn: false, VpnKeepAlive: false);
                StatusText.Text = "偏好文件无法读取，已隐藏地址并暂停公网探测。";
            }
            ApplyAppearance(preferences);
            await RestartCollector();
            await LoadAccounts();
        }
        catch (Exception ex) { StatusText.Text = "初始化失败：" + ex.Message; }
    }

    private void ShowFeedback(string message)
    {
        feedbackTimer.Stop();
        recentFeedback = StatusText.Text = message;
        feedbackTimer.Start();
    }

    private void Receive(NetworkSnapshot snapshot)
    {
        if (demo != null && preferences.PauseExternalProbes)
            snapshot = snapshot with { Egress = new(null, null, true, false), Gpt = new("已关闭") };
        History.Observe(snapshot, latest != null && latest.Link.Sig != snapshot.Link.Sig);
        var resumed = interrupted;
        SetSamplingPaused(false);
        latest = snapshot;
        if (Totals.Add(snapshot.Speed) && HistoryPage.IsVisible) UpdateTotals();
        // Hidden tray instances keep collecting samples, but do not update the visual tree.
        if (IsVisible) DataContext = new DashboardViewModel(snapshot, preferences.HideAddresses, History.ObservedOutage);
        Traffic.Add(snapshot, Traffic.IsVisible);
        if (demo != null) return;
        ObserveVpn(snapshot);
        var tip = DashboardViewModel.TrayTip(snapshot);
        if (tray.Text != tip) tray.Text = tip;
        SetIcon(snapshot.Overall);
        if (resumed || StatusText.Text == "正在更新网络状态…") StatusText.Text = DashboardViewModel.SamplingLabel(snapshot);
        _ = automatic.ObserveAsync(snapshot, !Editing && !authenticating && defaultAccount != null,
            accounts.Automatic, text => StatusText.Text = text);
    }

    private void Unavailable(string message)
    {
        vpn.Reset();
        History.Interrupt();
        latest = null;
        Traffic.Reset();
        automatic.InvalidateResult();
        DataContext = null;
        SetSamplingPaused(true);
        tray.Text = "NetCenter · 采集已中断";
        SetIcon("warn");
        StatusText.Text = message;
    }

    private void SetIcon(string severity)
    {
        if (iconState == severity) return;
        iconState = severity;
        var previous = customIcon;
        try { customIcon = new System.Drawing.Icon(paths.Icon(severity)); }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            customIcon = null;
        }
        tray.Icon = customIcon ?? System.Drawing.SystemIcons.Information;
        previous?.Dispose();
    }
}
