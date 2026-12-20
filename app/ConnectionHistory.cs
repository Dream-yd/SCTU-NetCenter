using System.Collections.ObjectModel;

namespace NetCenter;

internal enum HistoryTopic { Network, Portal, Services }

internal sealed record ConnectionEvent(HistoryTopic Topic, string Time, string Title, string Detail, string Severity);

// Store labels only. Neither a network snapshot nor a link identifier belongs in history.
internal sealed class ConnectionHistory
{
    private const int Limit = 50;
    private readonly ObservableCollection<ConnectionEvent> entries = [];
    private State? previous;
    private bool interrupted;
    private long? disconnectedAt;
    public TimeSpan? ObservedOutage => disconnectedAt is long start ? clock.GetElapsedTime(start) : null;
    private sealed record State(bool Connected, string Link, string Portal, string Guard, string Hotspot, string Clash);

    private readonly TimeProvider clock;
    public ReadOnlyObservableCollection<ConnectionEvent> Entries { get; }

    public ConnectionHistory(TimeProvider clock)
    {
        this.clock = clock;
        Entries = new(entries);
    }

    public void Clear()
    {
        entries.Clear();
        disconnectedAt = !interrupted && previous?.Connected == false ? clock.GetTimestamp() : null;
    }

    public void Interrupt()
    {
        if (interrupted) return;
        interrupted = true;
        disconnectedAt = null;
        Add(HistoryTopic.Network, "采集暂停", "等待采集器恢复，期间的连接状态未知", "warn");
    }

    public void Observe(NetworkSnapshot snapshot, bool changedNetwork)
    {
        var link = snapshot.Link;
        var connected = link.EthUp || link.WifiUp;
        var connection = NetworkDiagnostics.Connection(link);
        if (connected && string.IsNullOrEmpty(link.EthIp) && string.IsNullOrEmpty(link.WifiIp))
            connection += " · 等待地址";
        var guard = NetworkDiagnostics.Protection(snapshot);
        var current = new State(connected, connection, NetworkDiagnostics.Portal(snapshot.Portal),
            NetworkDiagnostics.Guard(guard),
            HotspotDisplay.State(snapshot.Hotspot?.State ?? ""),
            NetworkDiagnostics.ClashStatus(snapshot.Clash?.Core, snapshot.Clash?.Tun));
        var old = previous;
        previous = current;

        if (interrupted || old == null)
        {
            Add(HistoryTopic.Network, interrupted ? "采集恢复" : "开始监测", $"{connection} · {current.Portal}", snapshot.Overall);
            interrupted = false;
            if (!connected) disconnectedAt = clock.GetTimestamp();
            return;
        }

        if (current.Link != old.Link || changedNetwork)
        {
            if (!connected)
            {
                disconnectedAt ??= clock.GetTimestamp();
                if (old.Link != current.Link) Add(HistoryTopic.Network, "网络断开", "未检测到活动的有线网络或 Wi-Fi", "err");
            }
            else
            {
                var detail = connection;
                if (disconnectedAt is long start)
                {
                    var elapsed = clock.GetElapsedTime(start);
                    detail += elapsed.TotalSeconds < 1 ? " · 断开不足 1 秒" : " · 断开约 " + Duration(elapsed);
                }
                Add(HistoryTopic.Network, !old.Connected ? "链路恢复" : "网络变化", detail, "ok");
                disconnectedAt = null;
            }
        }
        if (connected && old.Portal != current.Portal)
            Add(HistoryTopic.Portal, "校园门户", current.Portal, snapshot.Portal.Severity);
        if (old.Clash != current.Clash || old.Connected && connected && old.Guard != current.Guard)
            Add(HistoryTopic.Services, "Clash 状态变化", $"{current.Clash} · 校园保护{current.Guard}",
                guard is GuardStatus.TunConflict or GuardStatus.Unconfirmed ? "warn" : "idle");
        if (old.Hotspot != current.Hotspot)
            Add(HistoryTopic.Services, "移动热点", current.Hotspot, "idle");
    }

    private static string Duration(TimeSpan elapsed) => elapsed.TotalMinutes switch
    {
        < 1 => $"{(int)elapsed.TotalSeconds} 秒",
        < 60 => $"{(int)elapsed.TotalMinutes} 分 {elapsed.Seconds} 秒",
        _ => $"{(int)elapsed.TotalHours} 小时 {elapsed.Minutes} 分"
    };

    private void Add(HistoryTopic topic, string title, string detail, string? severity)
    {
        if (entries.Count == Limit) entries.RemoveAt(Limit - 1);
        entries.Insert(0, new(topic, clock.GetLocalNow().ToString("MM-dd HH:mm:ss"), title, detail,
            severity is "ok" or "warn" or "err" ? severity : "idle"));
    }
}
