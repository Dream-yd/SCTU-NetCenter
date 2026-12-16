using System.IO;

namespace NetCenter;

internal sealed record RuntimePaths(string Root, string Data, string Campus, string Hotspot)
{
    public string Backend => Path.Combine(Root, "backend", "backend.py");
    public string Collector => Path.Combine(Root, "backend", "collector.ps1");
    public string Keeper => Path.Combine(Root, "support", "hotspot", "Keep-HotspotOn.ps1");
    public string ClearOverride => Path.Combine(Root, "backend", "clear_hotspot_override.ps1");
    public string ClearCache => Path.Combine(Root, "support", "tools", "clear-stale-cache.ps1");
    public string CampusLog => Path.Combine(Campus, "campus_auth.log");
    public string Icon(string severity) => Path.Combine(Root, "assets", $"icon-tray-{severity}.ico");

    public static RuntimePaths Resolve(string root)
    {
        static string? Override(string key) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
            ? Path.GetFullPath(Environment.ExpandEnvironmentVariables(value)) : null;
        var isolated = Override("NETCENTER_DATA_DIR");
        var data = isolated ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".netcenter-next");
        string State(string variable, string folder, string legacy, string marker) =>
            Override(variable) ?? (isolated == null && File.Exists(Path.Combine(legacy, marker))
                && File.Exists(Path.Combine(legacy, "config.json")) ? legacy : Path.Combine(data, folder));

        return new(root, data,
            State("NETCENTER_CAMPUS_DIR", "campus", @"E:\CampusAuth", "campus_auth.py"),
            State("NETCENTER_HOTSPOT_DIR", "hotspot", @"E:\MobileHotspotKeeper", "Keep-HotspotOn.ps1"));
    }

    public void ConfigureChildren()
    {
        // Process scope only. No registry, scheduled tasks or global environment edits.
        Environment.SetEnvironmentVariable("NETCENTER_DATA_DIR", Data);
        Environment.SetEnvironmentVariable("NETCENTER_CAMPUS_DIR", Campus);
        Environment.SetEnvironmentVariable("NETCENTER_HOTSPOT_DIR", Hotspot);
        Environment.SetEnvironmentVariable("NETCENTER_KEEPER", Keeper);
        foreach (var (folder, template) in new[] { (Campus, "campus-auth"), (Hotspot, "hotspot") })
        {
            var destination = Path.Combine(folder, "config.json");
            if (File.Exists(destination)) continue;
            Directory.CreateDirectory(folder);
            try { File.Copy(Path.Combine(Root, "support", template, "config.example.json"), destination); }
            catch (IOException) when (File.Exists(destination)) { } // Another instance initialized it.
        }
    }

    public string Python()
    {
        var selected = Environment.GetEnvironmentVariable("NETCENTER_PYTHON");
        if (!string.IsNullOrWhiteSpace(selected))
            return File.Exists(selected) ? Path.GetFullPath(selected) : throw new FileNotFoundException("请检查 NETCENTER_PYTHON 指定的解释器。");
        var embedded = Path.Combine(Root, "runtime", "python.exe");
        if (File.Exists(embedded)) return embedded;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var preferred = Path.Combine(local, "Programs", "Python", "Python311", "python.exe");
        if (File.Exists(preferred)) return preferred;
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var path = folder.Trim('"');
            if (!Path.IsPathFullyQualified(path) || path.EndsWith("WindowsApps", StringComparison.OrdinalIgnoreCase)) continue;
            var candidate = Path.Combine(path, "python.exe");
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("未找到 Python，请安装 Python 3.11 和 pywin32，或设置 NETCENTER_PYTHON。");
    }
}
