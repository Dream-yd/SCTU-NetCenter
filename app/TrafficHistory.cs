namespace NetCenter;

// Only local sample time and rates are retained. The newest sample has age zero.
internal sealed class TrafficHistory
{
    public const int Capacity = 60;
    internal readonly record struct Reading(double? Down, double? Up);
    private readonly Reading[] samples = new Reading[Capacity];
    private readonly DateTimeOffset[] times = new DateTimeOffset[Capacity];
    private int next;
    public int Count { get; private set; }
    private int Index(int age) => age >= 0 && age < Count
        ? (next + Capacity - age - 1) % Capacity : throw new ArgumentOutOfRangeException(nameof(age));
    public Reading this[int age] => samples[Index(age)];
    public DateTimeOffset TimeAt(int age) => times[Index(age)];

    public void Clear() => Count = next = 0;

    public void Add(SpeedState? speed)
    {
        static double? Rate(double? value) => value is >= 0 && double.IsFinite(value.Value) ? value : null;
        samples[next] = new(Rate(speed?.Rx), Rate(speed?.Tx));
        times[next] = speed?.MeasuredAt ?? DateTimeOffset.Now;
        next = (next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
    }

    public Reading Peak()
    {
        double? down = null, up = null;
        for (var age = 0; age < Count; ++age)
        {
            var value = this[age];
            if (value.Down > (down ?? -1)) down = value.Down;
            if (value.Up > (up ?? -1)) up = value.Up;
        }
        return new(down, up);
    }

    public int? AgeAt(double x, double width)
    {
        if (Count == 0 || width <= 0 || !double.IsFinite(width) || x < 0 || x > width || !double.IsFinite(x)) return null;
        var age = (int)Math.Round((width - x) * (Capacity - 1) / width);
        return age < Count ? age : null;
    }

    public string Describe(int? age)
    {
        if (Count == 0) return "等待网速采样";
        var reading = age is int index ? this[index] : Peak();
        var label = age is int i ? TimeAt(i).ToString(TimeAt(i).Date == TimeAt(0).Date ? "HH:mm:ss" : "MM-dd HH:mm:ss")
            : $"最近 {Count} 次峰值";
        if (reading.Down == null && reading.Up == null)
            return age == null ? "暂无有效网速读数" : $"{label}  ·  暂无读数";
        return $"{label}    ↓ {Format(reading.Down)}    ↑ {Format(reading.Up)}";
    }

    private static string Format(double? bytes) => bytes switch
    {
        null => "--",
        < 1024 => $"{bytes:0} B/s",
        < 1048576 => $"{bytes / 1024:0} KB/s",
        < 1073741824 => $"{bytes / 1048576:0.0} MB/s",
        _ => $"{bytes / 1073741824:0.00} GB/s"
    };
}
