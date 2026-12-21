namespace Luxi;

public partial class BrowserWindow
{
    private static readonly (string Key, string Site, string Prefix)[] SearchShortcuts =
    [
        ("g", "Google", "https://www.google.com/search?q="),
        ("ddg", "DuckDuckGo", "https://duckduckgo.com/?q="),
        ("!yt", "YouTube", "https://www.youtube.com/results?search_query="),
        ("!w", "Wikipedia", "https://en.wikipedia.org/w/index.php?search="),
        ("!gh", "GitHub", "https://github.com/search?q="),
        ("!maps", "Google Maps", "https://www.google.com/maps/search/?api=1&query="),
        ("!img", "Google Images", "https://www.google.com/search?tbm=isch&q=")
    ];

    private void ShowKeyboardGuide()
    {
        var rows = new List<ActionRow>
        {
            new("New tab", "Ctrl+T", () => NewTab()),
            new("Address bar", "Ctrl+L", FocusChromeAddress),
            new("Next tab", "Ctrl+Tab", () => CycleTab(1)),
            new("Previous tab", "Ctrl+Shift+Tab", () => CycleTab(-1)),
            new("Last tab", "Ctrl+9", () =>
            {
                if (tabs.LastOrDefault(tab => tab.Data.Workspace == workspace) is { } last) SelectTab(last);
            }),
            new("Duplicate tab", "Ctrl+Shift+K", () => { if (focused is { } tab) DuplicateTab(tab); }),
            new("Reopen closed tab", "Ctrl+Shift+T", ReopenTab),
            new("Command palette", "Ctrl+Shift+P", ShowPalette),
            new("My day", "Ctrl+Shift+E", () => ShowDockTool("day")),
            new("Clean up tabs", "Ctrl+Shift+U", ShowTabCleanup),
            new("Search all tabs", "Ctrl+Shift+Space", ToggleSwitcher),
            new("Split view or swap sides", "Ctrl+Shift+L", () => { if (comparison == null) ShowSplitPicker(); else SwapPanes(); }),
            new("Mute or unmute tab", "Ctrl+M", () => { if (focused != null) ToggleAudio(focused); }),
            new("Find in page", "Ctrl+F · Enter or Shift+Enter", FindInPage),
            new("Reload", "Ctrl+R", ReloadPage),
            new("Private window", "Ctrl+Shift+N", () => new BrowserWindow(true).Show()),
            new("History", "Ctrl+H", () => ShowLibrary("History")),
            new("Downloads", "Ctrl+J", ShowDownloads),
            new("Reset zoom", "Ctrl+0", ResetZoom)
        };
        foreach (var shortcut in SearchShortcuts)
            rows.Add(new("Search " + shortcut.Site, shortcut.Key + " …", () =>
            {
                NewTab();
                SendChrome(new { type = "search-prefix", prefix = shortcut.Key });
            }));
        ShowActions("Keyboard shortcuts", rows,
            "Ctrl+1–8 jumps to a tab. Alt+Enter opens a search in a new tab. Try 5 km to mi or (42 + 8) / 2 in Speed Dial.");
    }
}
