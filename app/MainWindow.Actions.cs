using System.Diagnostics;
using System.IO;
using System.Windows;

namespace NetCenter;

public partial class MainWindow
{
    private readonly HashSet<string> runningScripts = new(StringComparer.OrdinalIgnoreCase);
    private bool modalOpen;

    private void HotspotClick(object sender, RoutedEventArgs e) => OpenWindowsSettings("ms-settings:network-mobilehotspot");
    private void BluetoothClick(object sender, RoutedEventArgs e) => OpenBluetoothReceiver();
    private void OpenBluetoothReceiver()
    {
        try { BluetoothReceiverLauncher.Open(AppContext.BaseDirectory); ShowFeedback("已打开蓝牙音频"); }
        catch (Exception ex) { OpenPanel(); StatusText.Text = "蓝牙音频打开失败：" + ex.Message; }
    }
    private async Task RunAction(object? sender, string script, string label, int? additionalSuccessCode = null)
    {
        var action = script == paths.ClearOverride ? paths.Keeper : script;
        if (!runningScripts.Add(action))
        {
            StatusText.Text = "对应操作正在进行，请稍候。";
            return;
        }
        var button = sender as System.Windows.Controls.Button;
        if (button != null) button.IsEnabled = false;
        StatusText.Text = label + "处理中…";
        try {
            if (!File.Exists(script)) throw new FileNotFoundException("找不到操作脚本", script);
            var result = await PowerShellActionRunner.RunAsync(script);
            StatusText.Text = PowerShellActionRunner.Describe(label, result, additionalSuccessCode);
        } catch (Exception ex) { StatusText.Text = label + "失败：" + ex.Message; }
        finally { runningScripts.Remove(action); if (button != null) button.IsEnabled = true; }
    }
    private async void ClearHotspotOverride()
    {
        OpenPanel();
        if (Confirm("清除热点手动覆盖", "清除手动覆盖后将按当前链路重新执行热点策略，热点状态可能变化。继续吗？"))
            await RunAction(null, paths.ClearOverride, "清除热点覆盖");
    }

    private bool Confirm(string title, string message)
    {
        modalOpen = true;
        try
        {
            return System.Windows.MessageBox.Show(this, message, title, MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        finally
        {
            modalOpen = false;
            focusGuardUntil = DateTime.UtcNow.AddMilliseconds(300);
        }
    }

    private void OpenCampusLog()
    {
        var file = paths.CampusLog;
        if (!File.Exists(file)) { OpenPanel(); StatusText.Text = "找不到校园认证日志"; return; }
        try
        {
            var start = new ProcessStartInfo("notepad.exe") { UseShellExecute = true };
            start.ArgumentList.Add(file);
            Process.Start(start);
        }
        catch (Exception ex) { OpenPanel(); StatusText.Text = "打开日志失败：" + ex.Message; }
    }
}
