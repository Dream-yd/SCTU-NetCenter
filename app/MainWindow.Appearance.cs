using Microsoft.Win32;
using System.IO;
using System.Windows;

namespace NetCenter;

public partial class MainWindow
{
    private void InitializeAppearance(bool preview)
    {
        foreach (var choice in new[] { LightMode, DarkMode, SystemMode })
            choice.Checked += (_, _) => { if (SettingsPage.IsVisible) PreviewAppearance(); };
        SettingsPage.IsVisibleChanged += (_, _) =>
        {
            if (SettingsPage.IsVisible) PreviewAppearance();
            else if (!exiting) ApplyAppearance(preferences);
        };
        if (preview) return;
        SystemEvents.UserPreferenceChanged += SystemAppearanceChanged;
        Closed += (_, _) => SystemEvents.UserPreferenceChanged -= SystemAppearanceChanged;
    }

    private void SystemAppearanceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (exiting) return;
            if (SettingsPage.IsVisible)
            {
                if (SystemMode.IsChecked == true) PreviewAppearance();
            }
            else if (preferences.FollowSystem) ApplyAppearance(preferences);
        });
    }

    private static bool? SystemDarkMode()
    {
        try
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            return Registry.GetValue(key, "AppsUseLightTheme", null) switch { 0 => true, 1 => false, _ => null };
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    private void PreviewAppearance() => ApplyTheme(SystemMode.IsChecked == true
        ? SystemDarkMode() ?? preferences.DarkMode : DarkMode.IsChecked == true);

    private void ApplyAppearance(Preferences saved) =>
        ApplyTheme(saved.UseDarkPalette(saved.FollowSystem ? SystemDarkMode() : null));

    private bool darkTheme;
    internal void ApplyTheme(bool dark)
    {
        if (darkTheme == dark) return;
        var file = dark ? "Dark.xaml" : "Light.xaml";
        var palette = new ResourceDictionary { Source = new Uri($"/NetCenter;component/{file}", UriKind.Relative) };
        Resources.MergedDictionaries[^1] = palette;
        darkTheme = dark;
        if (tray.ContextMenuStrip is TrayMenu menu) menu.ApplyPalette(this);
    }
}
