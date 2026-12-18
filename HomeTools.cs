using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private void ShowDockTool(string key, object? payload = null)
    {
        if (!chromeReady || closing || promptFrame is not null || AtlasOpen || CaptureActive) return;
        if (fullscreen) ToggleFullscreen();
        CloseExtensionPopup();
        CloseChromePanel(notify: false);
        chromeView?.Focus();
        SendChrome(new { type = "tool", key, payload });
    }

    private static bool ValidAccent(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value[1..].All(Uri.IsHexDigit);

    private object HomeAppearance() => new
    {
        scene = dialBrush is not null ? "wallpaper" :
            preferences.DialScene is "orbit" or "plain" ? preferences.DialScene : "silk",
        accent = ValidAccent(preferences.Accent) ? preferences.Accent : "#FFFFFF",
        motion = preferences.SceneMotion,
        clock = preferences.ClockStyle is "12" or "off" ? preferences.ClockStyle : "24",
        seconds = preferences.ClockSeconds,
        shortcuts = preferences.ShowShortcuts,
        name = preferences.GreetingName is { Length: <= 36 } ? preferences.GreetingName : ""
    };

    private void EditHomeAppearance(JsonElement value)
    {
        if (!value.TryGetProperty("key", out var key) || !value.TryGetProperty("choice", out var choice)) return;
        bool apply = false;
        switch (key.GetString())
        {
            case "scene" when choice.GetString() is "silk" or "orbit" or "plain":
                preferences.DialScene = choice.GetString()!;
                apply = dialBrush is not null;
                preferences.DialWallpaper = "";
                break;
            case "accent" when ValidAccent(choice.GetString()):
                preferences.Accent = choice.GetString()!;
                break;
            case "clock" when choice.GetString() is "12" or "24" or "off":
                preferences.ClockStyle = choice.GetString()!;
                break;
            case "seconds": preferences.ClockSeconds = choice.GetBoolean(); break;
            case "motion": preferences.SceneMotion = choice.GetBoolean(); break;
            case "shortcuts": preferences.ShowShortcuts = choice.GetBoolean(); break;
            case "name" when choice.GetString() is { Length: <= 36 } name:
                preferences.GreetingName = name.Trim();
                break;
            case "reset":
                ResetHomeAppearance();
                preferences.DialWallpaper = "";
                apply = true;
                break;
            default: return;
        }
        if (apply) ApplyAppearance();
        ScheduleChromeState();
        Changed();
    }

    private void ResetHomeAppearance()
    {
        var defaults = new Preferences();
        preferences.Accent = defaults.Accent;
        preferences.DialScene = defaults.DialScene;
        preferences.SceneMotion = defaults.SceneMotion;
        preferences.ShowShortcuts = defaults.ShowShortcuts;
        preferences.ClockStyle = defaults.ClockStyle;
        preferences.ClockSeconds = defaults.ClockSeconds;
        preferences.GreetingName = defaults.GreetingName;
    }
}
