using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Luxi;

public partial class BrowserWindow
{
    private void ShowChromeSettings(string query)
    {
        string section = query.Contains("appearance", StringComparison.OrdinalIgnoreCase) ? "Appearance & Liquid Glass"
            : query.Contains("memory", StringComparison.OrdinalIgnoreCase) ? "Memory"
            : query.Contains("startup", StringComparison.OrdinalIgnoreCase) ? "Startup and search"
            : query.Contains("export", StringComparison.OrdinalIgnoreCase) ? "Import and export"
            : "Settings";
        var rows = new List<ActionRow>();
        var defaults = new Preferences();
        void Change(Action update, bool appearance = false)
        {
            update();
            if (appearance) ApplyAppearance();
            else ScheduleChromeState();
            Changed();
            ShowChromeSettings(query);
        }
        void Toggle(string title, bool value, Action<bool> apply, bool appearance = false) =>
            rows.Add(new(title, value ? "On" : "Off", () => Change(() => apply(!value), appearance)));
        void Edit(string title, string value, Func<string, bool> apply, bool appearance = false) =>
            rows.Add(new(title, value, () =>
            {
                string? input = PromptInChrome(title, "Enter a value", value);
                if (input is not null)
                {
                    if (apply(input)) Change(() => { }, appearance);
                    else { status.Text = "Invalid value for " + title; ShowChromeSettings(query); }
                }
                else ShowChromeSettings(query);
            }));
        void Number(string title, int value, int low, int high, Action<int> apply, bool appearance = false) =>
            Edit(title, value.ToString(), input =>
            {
                if (!int.TryParse(input, out int number) || number < low || number > high) return false;
                apply(number);
                return true;
            }, appearance);
        void Choices(string title, string value, IEnumerable<string> choices, Action<string> apply, bool appearance = false) =>
            rows.Add(new(title, value, () => ShowActions(title,
                choices.Select(choice => new ActionRow(choice, choice == value ? "Selected" : "", () => Change(() => apply(choice), appearance))))));
        void Wallpaper(string title, string value, Action<string> apply)
        {
            rows.Add(new(title, value.Length == 0 ? "Default" : Path.GetFileName(value), () =>
            {
                var picker = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp" };
                if (picker.ShowDialog(this) == true) Change(() => apply(picker.FileName), true);
                else ShowChromeSettings(query);
            }));
            if (value.Length > 0) rows.Add(new("Clear " + title.ToLowerInvariant(), "", () => Change(() => apply(""), true)));
        }

        switch (section)
        {
            case "Appearance & Liquid Glass":
                foreach (var mode in new[] { "Light", "Dark", "System" })
                    rows.Add(new(mode + " mode", "Browser appearance", () => SendChrome(new { type = "theme-choice", mode })));
                rows.Add(new("Customize Speed Dial", "Scenes, colour and clock", () => ShowDockTool("customize")));
                Toggle("Vertical tabs", preferences.VerticalTabs, value => preferences.VerticalTabs = value, true);
                Toggle("Vertical tabs on the right", preferences.SidebarRight, value => preferences.SidebarRight = value, true);
                Number("Sidebar width", preferences.SidebarWidth, 145, 350, value => preferences.SidebarWidth = value);
                Number("Speed Dial columns", preferences.DialColumns, 2, 8, value => preferences.DialColumns = value);
                Wallpaper("Speed Dial background", preferences.DialWallpaper, value => preferences.DialWallpaper = value);
                Wallpaper("Browser frame background", preferences.FrameWallpaper, value => preferences.FrameWallpaper = value);
                Choices("Wallpaper scaling", preferences.WallpaperFit, ["Fill", "Fit", "Center", "Crop"], value => preferences.WallpaperFit = value, true);
                rows.Add(new("Reset appearance", "", () => Change(() =>
                {
                    preferences.VerticalTabs = defaults.VerticalTabs;
                    preferences.SidebarRight = defaults.SidebarRight;
                    preferences.SidebarWidth = defaults.SidebarWidth;
                    preferences.DialColumns = defaults.DialColumns;
                    preferences.DialWallpaper = defaults.DialWallpaper;
                    preferences.FrameWallpaper = defaults.FrameWallpaper;
                    preferences.WallpaperFit = defaults.WallpaperFit;
                    ResetHomeAppearance();
                }, true)));
                break;
            case "Memory":
                Choices("Preset", preferences.LowMemory ? "Low Memory" : "Balanced", ["Low Memory", "Balanced"], value =>
                {
                    preferences.LowMemory = value == "Low Memory";
                    preferences.LiveCap = preferences.LowMemory ? 2 : 6;
                    preferences.IdleSeconds = preferences.LowMemory ? 45 : 120;
                });
                Number("Ordinary live-view soft cap", preferences.LiveCap, 1, 20, value => preferences.LiveCap = value);
                Number("Idle time in seconds", preferences.IdleSeconds, 5, 3600, value => preferences.IdleSeconds = value);
                rows.Add(new("Reset memory settings", "", () => Change(() =>
                {
                    preferences.LowMemory = defaults.LowMemory;
                    preferences.LiveCap = defaults.LiveCap;
                    preferences.IdleSeconds = defaults.IdleSeconds;
                })));
                break;
            case "Startup and search":
                Toggle("Restore previous session", preferences.RestoreSession, value => preferences.RestoreSession = value);
                Toggle("Reopen protected tabs at startup", preferences.RestoreProtected, value => preferences.RestoreProtected = value);
                Toggle("Keep Luxi in the tray for notifications", preferences.BackgroundNotifications, value => preferences.BackgroundNotifications = value);
                Edit("Homepage", preferences.Homepage, value =>
                {
                    if (value.Length > 0 && !IsWebUrl(value)) return false;
                    preferences.Homepage = value;
                    return true;
                });
                Edit("Search URL with {query}", preferences.SearchUrl, value =>
                {
                    if (!value.Contains("{query}") || !IsWebUrl(value.Replace("{query}", "luxi"))) return false;
                    preferences.SearchUrl = value;
                    return true;
                });
                rows.Add(new("Reset startup and search", "", () => Change(() =>
                {
                    preferences.RestoreSession = defaults.RestoreSession;
                    preferences.BackgroundNotifications = defaults.BackgroundNotifications;
                    preferences.RestoreProtected = defaults.RestoreProtected;
                    preferences.Homepage = defaults.Homepage;
                    preferences.SearchUrl = defaults.SearchUrl;
                })));
                break;
            case "Import and export":
                rows.Add(new("Import settings", ".json", () =>
                {
                    ImportChromeSettings();
                    ShowChromeSettings(query);
                }));
                rows.Add(new("Export settings", ".json", () =>
                {
                    ExportChromeSettings();
                    ShowChromeSettings(query);
                }));
                break;
            default:
                rows.Add(new("Account", "Synced passwords, history and bookmarks", ShowAccounts));
                rows.Add(new("Set Luxi as default browser", "Confirm in Windows Default apps", SetDefaultBrowser));
                rows.Add(new("Appearance & Liquid Glass", "Tabs and wallpapers", () => ShowChromeSettings("appearance")));
                rows.Add(new("Memory", preferences.LowMemory ? "Low Memory" : "Balanced", () => ShowChromeSettings("memory")));
                rows.Add(new("Startup and search", preferences.SearchUrl == Preferences.GoogleSearch ? "Google" : "Custom search", () => ShowChromeSettings("startup")));
                if(!isPrivate) rows.Add(new("VPN and proxy", "Connection settings", () => NetworkPanel()));
                rows.Add(new("Import and export", "", () => ShowChromeSettings("export")));
                rows.Add(new("Check for updates", "GitHub Releases", CheckForUpdates));
                rows.Add(new("Uninstall Luxi Browser", "Open Windows Installed apps to remove Luxi and its local data", OpenInstalledApps));
                rows.Add(new("Extensions", "", OpenExtensionStore));
                rows.Add(new("Passwords and passkeys", "", ShowCredentials));
                break;
        }
        DisplayChromePanel(section, rows);
    }

    private void OpenInstalledApps()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true }); }
        catch (Win32Exception) { status.Text = "Open Settings → Apps → Installed apps in Windows and select Luxi Browser."; }
    }

    private void ImportChromeSettings()
    {
        var picker = new OpenFileDialog { Filter = "Luxi settings (*.json)|*.json" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(picker.FileName).Length > 1048576) throw new JsonException("Settings file exceeds 1 MiB.");
            var imported = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(picker.FileName), BrowserStore.Json);
            if (imported is null || imported.Version != 1 || imported.Homepage is null || imported.Accent is null ||
                imported.DialWallpaper is null || imported.FrameWallpaper is null || imported.WallpaperFit is null ||
                (imported.Homepage.Length > 0 && !IsWebUrl(imported.Homepage)) ||
                !imported.SearchUrl.Contains("{query}") || !IsWebUrl(imported.SearchUrl.Replace("{query}", "luxi")))
                throw new JsonException("This file does not contain supported Luxi settings.");

            var changed = typeof(Preferences).GetProperties()
                .Where(property => !Equals(property.GetValue(preferences), property.GetValue(imported))).ToArray();
            if (changed.Length == 0) { status.Text = "These settings already match."; return; }
            string summary = string.Join("\n", changed.Select(property =>
                $"{property.Name}: {property.GetValue(preferences)} → {property.GetValue(imported)}"));
            if (PromptInChrome("Apply imported settings?", summary, confirmOnly: true) is null) return;
            foreach (var property in changed) property.SetValue(preferences, property.GetValue(imported));
            ApplyAppearance();
            Changed();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { status.Text = ex.Message; }
    }

    private void ExportChromeSettings()
    {
        var picker = new SaveFileDialog { Filter = "Luxi settings (*.json)|*.json", FileName = "luxi-settings.json" };
        if (picker.ShowDialog(this) != true) return;
        try { File.WriteAllText(picker.FileName, JsonSerializer.Serialize(preferences, BrowserStore.Json)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { status.Text = ex.Message; }
    }
}
