using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;

namespace NetCenter;

public partial class MainWindow
{
    private bool readingVpn;
    private long nextVpnRead;
    private readonly VpnAutomation vpn = new(TimeProvider.System);
    private IPAddress? vpnTarget;
    private bool AutoVpnEnabled => preferences.AutoStartVpn ?? (vpnTarget != null);
    private bool KeepVpnEnabled => vpnTarget != null && (preferences.VpnKeepAlive ?? true);

    private static string? FindEasyConnect()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            var root = Environment.GetFolderPath(folder);
            if (!Path.IsPathFullyQualified(root)) continue;
            var path = Path.Combine(root, @"Sangfor\SSL\EasyConnect\EasyConnect.exe");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    internal static bool IsVpnAdapter(string description, OperationalStatus status) =>
        status == OperationalStatus.Up &&
        description.StartsWith("Sangfor SSL VPN CS Support System VNIC", StringComparison.OrdinalIgnoreCase);

    private static bool ProcessRunning(string name)
    {
        var found = Process.GetProcessesByName(name);
        foreach (var process in found) process.Dispose();
        return found.Length != 0;
    }

    private static VpnClientState ReadVpnClient()
    {
        if (FindEasyConnect() == null) return default;
        var running = ProcessRunning("EasyConnect");
        var service = running && ProcessRunning("SangforServiceClient");
        return new(true, running, service, service && NetworkInterface.GetAllNetworkInterfaces()
            .Any(n => IsVpnAdapter(n.Description, n.OperationalStatus)));
    }

    private async void ObserveVpn(NetworkSnapshot snapshot)
    {
        if (!OpenVpn.IsEnabled || demo != null || exiting) return;
        await vpn.ObserveAsync(snapshot, AutoVpnEnabled, KeepVpnEnabled ? vpnTarget : null,
            () => Task.Run(ReadVpnClient), () => LaunchVpn(automatic: true), VpnAutomation.CheckPort);
        if (!exiting) RefreshVpn();
    }

    private async void RefreshVpn()
    {
        if (!OpenVpn.IsEnabled || !OpenVpn.IsVisible || readingVpn || Environment.TickCount64 < nextVpnRead) return;
        readingVpn = true;
        try
        {
            var client = await Task.Run(ReadVpnClient);
            if (exiting) return;
            var status = client.Label;
            if (client.Adapter && KeepVpnEnabled && vpn.Status is "端口可达" or "端口未响应")
                status = vpn.Status;
            VpnLabel.Text = "校园 VPN · " + status;
            OpenVpn.ToolTip = status == "未找到客户端" ? "未在默认安装目录找到 EasyConnect" :
                $"点击打开 EasyConnect。自动操作：{vpn.Status}。\n网卡和端口状态不能确认登录，请在客户端查看。";
        }
        catch (Exception ex) when (ex is NetworkInformationException or InvalidOperationException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception) { VpnLabel.Text = "校园 VPN · 状态未知"; }
        finally
        {
            nextVpnRead = Environment.TickCount64 + 5000;
            readingVpn = false;
        }
    }

    private void VpnClick(object sender, RoutedEventArgs e) => LaunchVpn();

    private bool LaunchVpn(bool automatic = false)
    {
        if (!OpenVpn.IsEnabled || demo != null || exiting) return false;
        var path = FindEasyConnect();
        if (path != null)
        {
            try
            {
                if (automatic && ProcessRunning("EasyConnect")) return true;
                using var client = Process.Start(new ProcessStartInfo(path)
                    { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)!,
                      WindowStyle = automatic ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal });
                if (!automatic) ShowFeedback("已请求打开 EasyConnect，请在客户端确认登录状态");
                return true;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { }
        }
        if (automatic) return false;
        OpenPanel();
        ShowFeedback(path == null ? "未找到 EasyConnect，请安装学校提供的客户端" : "无法打开 EasyConnect，请检查客户端安装");
        return false;
    }
}
