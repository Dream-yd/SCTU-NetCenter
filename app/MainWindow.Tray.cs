using System.Windows;

namespace NetCenter;

public partial class MainWindow
{
    internal void RunTrayCommand(TrayCommand command)
    {
        if (exiting || demo != null || modalOpen) return;
        var args = new RoutedEventArgs();
        switch (command)
        {
            case TrayCommand.Dashboard:
                ShowDashboard(this, args);
                DashboardPage.ScrollToTop();
                OpenPanel();
                break;
            case TrayCommand.Mini:
                ShowPanel(true);
                break;
            case TrayCommand.History:
                ShowHistory(this, args);
                OpenPanel();
                break;
            case TrayCommand.Accounts:
                OpenPanel();
                ShowCampus(this, args);
                break;
            case TrayCommand.Settings:
                if (ActivePage != SettingsPage) ShowSettings(this, args);
                OpenPanel();
                break;
            case TrayCommand.Vpn:
                LaunchVpn();
                break;
            case TrayCommand.Bluetooth:
                OpenBluetoothReceiver();
                break;
            case TrayCommand.Hotspot:
                OpenPanel();
                _ = RunAction(null, paths.Keeper, "热点策略");
                break;
            case TrayCommand.ClearOverride:
                ClearHotspotOverride();
                break;
            case TrayCommand.ClearCache:
                OpenPanel();
                _ = RunAction(null, paths.ClearCache, "旧缓存", 10);
                break;
            case TrayCommand.Log:
                OpenCampusLog();
                break;
            case TrayCommand.Exit:
                exiting = true;
                Close();
                break;
        }
    }
}
