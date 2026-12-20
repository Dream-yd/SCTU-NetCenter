using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace NetCenter;

internal readonly record struct VpnClientState(bool Installed, bool Running, bool Service, bool Adapter)
{
    public string Label => !Installed ? "未找到客户端" : !Running ? "未运行" :
        Adapter && Service ? "网卡已启用" : "等待连接";
}

// Called on the dispatcher for every sample, including when the tray panel is hidden.
internal sealed class VpnAutomation(TimeProvider clock)
{
    private string? link;
    private long stableSince;
    private long? lastRead, lastProbe;
    private bool handled;
    private CancellationTokenSource? pending;
    internal string Status { get; private set; } = "等待读取";

    internal static IPAddress? ReadTarget(string data)
    {
        try
        {
            var text = File.ReadAllText(Path.Combine(data, "vpn-target.txt")).Trim();
            if (!IPAddress.TryParse(text, out var target) || target.AddressFamily != AddressFamily.InterNetwork ||
                text != target.ToString()) return null;
            var b = target.GetAddressBytes();
            return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168
                ? target : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static bool OffCampus(NetworkSnapshot state) =>
        state.Overall != "idle" && state.Portal is { Code: "offcampus", Severity: "idle" } &&
        state.Link is { CampusIps.Length: 0, CampusHint: false } l && (l.EthUp || l.WifiUp) &&
        (!l.EthUp || !string.IsNullOrEmpty(l.EthIp)) && (!l.WifiUp || !string.IsNullOrEmpty(l.WifiIp)) &&
        !string.IsNullOrWhiteSpace(l.DefaultRoute) &&
        (state.Clash?.CampusGuard == "OffCampus" || state.Clash is { Core: false, CampusGuard: "Unavailable" });

    internal void Reset()
    {
        pending?.Cancel();
        link = null;
        lastRead = lastProbe = null;
        handled = false;
        Status = "自动操作暂停";
    }

    internal async Task ObserveAsync(NetworkSnapshot state, bool start, IPAddress? target,
        Func<Task<VpnClientState>> read, Func<bool> launch, Func<IPAddress, CancellationToken, Task<bool>> probe)
    {
        if (!OffCampus(state) || !start && target == null) { Reset(); return; }
        if (link != state.Link.Sig)
        {
            Reset();
            link = state.Link.Sig;
            stableSince = clock.GetTimestamp();
            Status = "等待校外网络稳定";
            return;
        }
        if (pending != null || clock.GetElapsedTime(stableSince) < TimeSpan.FromSeconds(5) ||
            lastRead is long at && clock.GetElapsedTime(at) < TimeSpan.FromSeconds(5)) return;
        using var operation = new CancellationTokenSource();
        pending = operation;
        lastRead = clock.GetTimestamp();
        try
        {
            var client = await read();
            if (operation.IsCancellationRequested) return;
            if (client.Running) handled = true;
            if (!client.Installed || !client.Running || !client.Adapter || !client.Service)
            {
                Status = client.Label;
                if (start && client.Installed && !client.Running && !handled)
                {
                    // A manual exit on this connection must not lead to repeated pop-ups.
                    handled = true;
                    Status = launch() ? "已请求启动" : "启动失败";
                }
                return;
            }
            if (target == null) { Status = client.Label; return; }
            if (lastProbe is long previous && clock.GetElapsedTime(previous) < TimeSpan.FromMinutes(3)) return;
            lastProbe = clock.GetTimestamp();
            Status = "检查中";
            var reached = await probe(target, operation.Token);
            if (!operation.IsCancellationRequested) Status = reached ? "端口可达" : "端口未响应";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or
            System.Net.NetworkInformation.NetworkInformationException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!operation.IsCancellationRequested) Status = "状态未知";
        }
        finally { pending = null; }
    }

    internal static async Task<bool> CheckPort(IPAddress target, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        using var tcp = new TcpClient(AddressFamily.InterNetwork);
        try { await tcp.ConnectAsync(target, 3389, timeout.Token); return true; }
        catch (SocketException) { return false; }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { return false; }
    }
}
