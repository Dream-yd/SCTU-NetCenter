using System.IO;
using System.Text.Json;

namespace NetCenter;

internal sealed record Preferences(bool HideAddresses = false, bool PauseExternalProbes = false, int RefreshSeconds = 0, bool DarkMode = false,
    bool FollowSystem = false, bool? AutoStartVpn = null, bool? VpnKeepAlive = null)
{
    public bool UseDarkPalette(bool? systemDark) => FollowSystem ? systemDark ?? DarkMode : DarkMode;

    public static Preferences Load(string file)
    {
        string json;
        try { json = File.ReadAllText(file); }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        // An incomplete file must not silently opt the user back into external requests.
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(nameof(HideAddresses), out _) ||
            !root.TryGetProperty(nameof(PauseExternalProbes), out _))
            throw new InvalidDataException("偏好设置缺少隐私选项。");
        var settings = root.Deserialize<Preferences>();
        if (settings == null || settings.RefreshSeconds is not (0 or 1 or 2 or 5))
            throw new InvalidDataException("偏好设置格式不正确。");
        return settings;
    }

    public void Save(string file)
    {
        var folder = Path.GetDirectoryName(file)!;
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, $".preferences-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
