using System.Globalization;
using System.Windows.Threading;

namespace NetCenter;

// This session is entirely in-memory. It does not start the collector or the account backend.
internal sealed class DemoSession(Action<NetworkSnapshot> receive)
{
    private readonly DispatcherTimer timer = new();
    private readonly Random random = new(24);
    private int sample;
    private int scenario;

    public string NextScenario()
    {
        scenario = (scenario + 1) % 4;
        Tick();
        return scenario switch
        {
            1 => "校园网待认证",
            2 => "网络已断开",
            3 => "校外 Wi-Fi",
            _ => "校园网已放行"
        };
    }

    public void Start()
    {
        timer.Tick += (_, _) => Tick();
        var now = DateTimeOffset.Now;
        for (int i = 59; i > 0; i--) Tick(now.AddSeconds(-i));
        Refresh(1);
    }

    public void Refresh(int seconds)
    {
        timer.Interval = TimeSpan.FromSeconds(seconds == 0 ? 1 : seconds);
        timer.Start();
        Tick();
    }

    public void Stop() => timer.Stop();

    private void Tick(DateTimeOffset? timestamp = null)
    {
        var wave = Math.Sin(sample * 0.23);
        var burst = sample % 24 is >= 15 and <= 19 ? 1.8 : 0;
        var down = 1.2 + wave * 0.65 + random.NextDouble() + burst;
        var up = 140 + random.Next(360) + (sample % 12 == 0 ? 410 : 0);
        sample++;
        var online = new NetworkSnapshot(
            new("demo", "示例有线网络  ·  192.0.2.24", true, false, "192.0.2.24", null,
                "以太网 → 192.0.2.1", ["192.0.2.24"]),
            new("authorized", "已放行", 8, "ok"), new("192.0.2.24"),
            new("On", "On", null, 2), new(true, false, "Locked"),
            new(down.ToString("0.0", CultureInfo.InvariantCulture) + " MB/s", $"{up} KB/s", down * 1048576, up * 1024, timestamp ?? DateTimeOffset.Now),
            new("TUN 未开"), new("203.0.113.42", null, false, true), "ok",
            Math.Max(1, (int)timer.Interval.TotalSeconds));
        var frame = scenario switch
        {
            1 => online with
            {
                Portal = new("walled", "需要认证", 12, "warn"), Session = null,
                Speed = new("2 KB/s", "1 KB/s", 2048, 1024),
                Egress = new(null, null, false, true), Overall = "warn"
            },
            2 => online with
            {
                Link = new("demo-offline", "暂无网络连接", false, false, null, null, null, []),
                Portal = new("offcampus", "非校园网", -1, "idle"), Session = null,
                Hotspot = new("Off", null, null, 0), Clash = new(true, false, "OffCampus"),
                Speed = null, Egress = new(null, null, false, true), Gpt = new("无网络"), Overall = "err"
            },
            3 => online with
            {
                Link = new("demo-wifi", "示例 Wi-Fi  ·  192.0.2.90", false, true, null, "192.0.2.90",
                    "Wi-Fi → 192.0.2.1", []),
                Portal = new("offcampus", "非校园网", -1, "idle"), Session = null,
                Hotspot = new("Off", null, null, 0), Clash = new(true, false, "OffCampus")
            },
            _ => online
        };
        if (frame.Speed is { Rx: double rx, Tx: double tx } speed)
            frame = frame with { Speed = speed with
            {
                ReceivedBytes = (long)(rx * frame.RefreshSeconds),
                SentBytes = (long)(tx * frame.RefreshSeconds)
            } };
        receive(frame);
    }
}
