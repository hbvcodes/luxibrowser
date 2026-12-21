using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Web.WebView2.Wpf;

namespace Luxi;

public enum ResourceMode { Default, MemorySaver, Performance }
public enum ViewState { Unloaded, Restoring, Live, Suspended }

public sealed class TabRecord
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "Speed Dial";
    public string Workspace { get; set; } = "Main";
    public string Group { get; set; } = "";
    public bool Pinned { get; set; }
    public bool Muted { get; set; }
    public bool KeepRunning { get; set; }
    public ResourceMode Mode { get; set; }
    public double Zoom { get; set; } = 1;
    public double Scroll { get; set; }
}

public sealed class BrowserTab(TabRecord record)
{
    // Stable across moves and workspace switches, never saved to session data.
    internal Guid InstanceId { get; } = Guid.NewGuid();
    public TabRecord Data { get; } = record;
    public WebView2CompositionControl? View { get; set; }
    public ViewState State { get; set; }
    public DateTime LastActive { get; set; } = DateTime.UtcNow;
    public int Downloads { get; set; }
    public bool HeldUnloaded { get; set; }
    public bool Failed { get; set; }
    internal bool RecordNextNavigation { get; set; }
    public WebView2CompositionControl? AccountView { get; internal set; }
    internal string? LocalDocument { get; set; }
    internal bool Loading { get; set; }
    internal bool Playing { get; set; }
}

public sealed record Link(string Title, string Url)
{
    public bool IsSearch { get; init; }
}
public sealed record Snapshot(string Name, List<TabRecord> Tabs);
public sealed class Preferences
{
    internal const string GoogleSearch = "https://www.google.com/search?q={query}";
    private const string LegacySearch = "https://www.bing.com/search?q={query}";
    private string searchUrl = GoogleSearch;

    public int Version { get; set; } = 1;
    public bool LowMemory { get; set; } = true;
    public int LiveCap { get; set; } = 2;
    public int IdleSeconds { get; set; } = 45;
    public bool VerticalTabs { get; set; }
    public bool RestoreProtected { get; set; }
    public bool RestoreSession { get; set; } = true;
    public bool BackgroundNotifications { get; set; } = true;
    public string Homepage { get; set; } = "";
    public string SearchUrl
    {
        get => searchUrl;
        set => searchUrl = string.Equals(value?.Trim(), LegacySearch, StringComparison.OrdinalIgnoreCase)
            ? GoogleSearch : value ?? GoogleSearch;
    }
    public string Accent { get; set; } = "#FFFFFF";
    public string DialWallpaper { get; set; } = "";
    public string FrameWallpaper { get; set; } = "";
    public string WallpaperFit { get; set; } = "Fill";
    public bool SidebarRight { get; set; }
    public int SidebarWidth { get; set; } = 235;
    public int DialColumns { get; set; } = 4;
    public string DialScene { get; set; } = "silk";
    public bool SceneMotion { get; set; } = true;
    public string ClockStyle { get; set; } = "24";
    public bool ClockSeconds { get; set; }
    public bool ShowShortcuts { get; set; } = true;
    public string GreetingName { get; set; } = "";
}
public sealed class SessionData
{
    public string Workspace { get; set; } = "Main";
    public int Selected { get; set; }
    public List<string> Workspaces { get; set; } = ["Main"];
    public List<TabRecord> Tabs { get; set; } = [];
}
public sealed class LibraryData
{
    public Dictionary<string, List<string>> SavedTags { get; set; } = [];
    public List<Link> Bookmarks { get; set; } = [];
    public List<Link> History { get; set; } = [];
    public List<Link> Reading { get; set; } = [];
    public HashSet<string> ReadingRead { get; set; } = [];
    public List<Snapshot> Snapshots { get; set; } = [];
    public Dictionary<string, ResourceMode> SiteModes { get; set; } = [];
    public Dictionary<string, string> ExtensionFolders { get; set; } = [];
}

internal static class BrowserStore
{
    internal static string Root { get; } = Environment.GetEnvironmentVariable("LUXI_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Luxi Browser");
    internal static JsonSerializerOptions Json { get; } = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    internal static T Read<T>(string name) where T : new()
    {
        var path = Path.Combine(Root, name);
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            try { return JsonSerializer.Deserialize<T>(File.ReadAllText(candidate), Json) ?? new T(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return new T();
    }

    internal static Task Write(string name, string json, bool keepBackup = true) =>
        Task.Run(() => WriteAtomic(name, json, keepBackup));

    internal static void WriteAtomic(string name, string json, bool keepBackup)
    {
        Directory.CreateDirectory(Root);
        var destination = Path.Combine(Root, name);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, json);
            if (!keepBackup)
            {
                File.Move(temporary, destination, overwrite: true);
                File.Delete(destination + ".bak");
            }
            else if (File.Exists(destination))
                File.Replace(temporary, destination, destination + ".bak");
            else
                File.Move(temporary, destination);
        }
        finally { File.Delete(temporary); }
    }
}
