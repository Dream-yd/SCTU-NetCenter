using System.Globalization;

namespace NetCenter;

// Only complete counter differences count. NetCenter does not estimate missing intervals.
internal sealed class TransferTotals
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];
    private decimal received;
    private decimal sent;
    private bool hasData;

    public string Received => hasData ? Format(received) : "—";
    public string Sent => hasData ? Format(sent) : "—";
    public bool HasData => hasData;

    public bool Add(SpeedState? speed)
    {
        if (speed is not { ReceivedBytes: >= 0, SentBytes: >= 0 }) return false;
        received += speed.ReceivedBytes.Value;
        sent += speed.SentBytes.Value;
        hasData = true;
        return true;
    }

    public void Clear()
    {
        hasData = false;
        received = sent = 0;
    }

    private static string Format(decimal bytes)
    {
        int unit = 0;
        while (bytes >= 1024 && unit < Units.Length - 1) { bytes /= 1024; ++unit; }
        return bytes.ToString(unit == 0 ? "0" : "0.##", CultureInfo.CurrentCulture) + " " + Units[unit];
    }
}
