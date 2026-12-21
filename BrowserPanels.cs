using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Luxi;

public partial class BrowserWindow
{
    private static bool Matches(string query, params string[] fields) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
            fields.Any(field => field.Contains(word, StringComparison.OrdinalIgnoreCase)));

    private static MenuItem Item(string label, Action action, string shortcut = "")
    {
        var item = new MenuItem { Header = label, InputGestureText = shortcut };
        item.Click += (_, _) => action();
        return item;
    }

    private ContextMenu TabMenu(BrowserTab tab)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Duplicate tab", () => DuplicateTab(tab), "Ctrl+Shift+K"));
        menu.Items.Add(Item("Copy tab link", () => CopyTabLink(tab)));
        if (tab.View?.CoreWebView2 is { } core)
        {
            bool mute = !core.IsMuted;
            menu.Items.Add(Item(mute ? "Mute tab" : "Unmute tab", () =>
            {
                if (tab.View?.CoreWebView2 is { } current) current.IsMuted = mute;
            }));
        }
        menu.Items.Add(Item(tab.Data.Pinned ? "Unpin tab" : "Pin tab", () =>
        {
            tab.Data.Pinned = !tab.Data.Pinned;
            if (tab.Data.Pinned) { tabs.Remove(tab); tabs.Insert(0, tab); }
            RefreshTabs();
            Changed();
        }));
        if (tab == comparison) menu.Items.Add(Item("Close Split View", CloseComparison));
        else if (tab != active) menu.Items.Add(Item("Open in Split View", () => OpenComparison(tab)));
        var position = new MenuItem { Header = "Move tab" };
        position.Items.Add(Item("Move to start", () => MoveToEdge(tab, first: true)));
        position.Items.Add(Item("Move to end", () => MoveToEdge(tab, first: false)));
        var groups = new MenuItem { Header = "Move to group" };
        foreach (string name in tabs.Where(t => t.Data.Workspace == tab.Data.Workspace).Select(t => t.Data.Group)
            .Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            groups.Items.Add(Item(name, () => SetTabGroup(tab, name)));
        groups.Items.Add(Item("New group", () =>
        {
            string? name = Prompt("New tab group", "Group name");
            if (!string.IsNullOrWhiteSpace(name)) SetTabGroup(tab, name);
        }));
        if (tab.Data.Group.Length > 0) groups.Items.Add(Item("Remove from group", () => SetTabGroup(tab, "")));
        position.Items.Add(groups);
        var move = new MenuItem { Header = "Move to workspace" };
        foreach (string name in workspaces.Where(name => name != tab.Data.Workspace))
            move.Items.Add(Item(name, () =>
            {
                tab.Data.Workspace = name;
                if (IsForeground(tab)) SelectTab(tab);
                else { RefreshTabs(); Changed(); }
            }));
        if (move.HasItems) position.Items.Add(move);
        menu.Items.Add(position);
        var resources = new MenuItem { Header = "Tab resources" };
        var keep = Item("Keep running in background", () =>
        {
            tab.Data.KeepRunning = !tab.Data.KeepRunning;
            UpdateProtection(tab);
        });
        keep.IsCheckable = true;
        keep.IsChecked = tab.Data.KeepRunning;
        resources.Items.Add(keep);
        var modes = new MenuItem { Header = "Resource mode" };
        foreach (var mode in Enum.GetValues<ResourceMode>())
        {
            var entry = Item(ModeName(mode), () =>
            {
                tab.Data.Mode = mode;
                UpdateProtection(tab);
            });
            entry.IsCheckable = true;
            entry.IsChecked = tab.Data.Mode == mode;
            modes.Items.Add(entry);
        }
        resources.Items.Add(modes);
        var unload = Item("Unload tab", () => ManualUnload(tab));
        unload.IsEnabled = tab.View is not null;
        resources.Items.Add(unload);
        menu.Items.Add(resources);
        menu.Items.Add(new Separator());
        menu.Items.Add(CloseMultipleMenu(tab));
        menu.Items.Add(Item("Close tab", () => CloseTab(tab), "Ctrl+W"));
        return menu;
    }

    private void SetTabGroup(BrowserTab tab, string group)
    {
        tab.Data.Group = group;
        var last = tabs.LastOrDefault(other => other != tab && other.Data.Workspace == tab.Data.Workspace && other.Data.Group == group);
        if (group.Length > 0 && last is not null)
        {
            tabs.Remove(tab);
            tabs.Insert(tabs.IndexOf(last) + 1, tab);
        }
        RefreshTabs();
        Changed();
    }

    private static string ModeName(ResourceMode mode) => mode switch
    {
        ResourceMode.MemorySaver => "Memory saver",
        ResourceMode.Performance => "Performance",
        _ => "Use browser default"
    };

    private void UpdateProtection(BrowserTab tab)
    {
        if (IsProtected(tab))
        {
            tab.HeldUnloaded = tab.Failed = false;
            _ = EnsureView(tab);
        }
        else tab.LastActive = DateTime.UtcNow;
        RefreshTabs();
        SyncAddress();
        Changed();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (promptFrame is not null) return;
        ModifierKeys modifiers = Keyboard.Modifiers;
        if (!HandleShortcut(e.Key == Key.System ? e.SystemKey : e.Key, modifiers)) return;
        e.Handled = true;
    }

    private bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (CaptureActive || receiptOpen) return false;
        if (key == Key.Space && modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { ToggleSwitcher(); return true; }
        if (switcherOpen) return false;
        if (modifiers == ModifierKeys.Shift && key == Key.F3)
        {
            if (findOwner == null) FindInPage(); else MoveFind(true);
            return true;
        }
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.A)
        {
            ToggleAtlas();
            return true;
        }
        if (AtlasOpen) return false;
        if (modifiers == ModifierKeys.None)
        {
            if (key == Key.Escape && findOwner != null) CloseFind();
            else if (key == Key.F3) { if (findOwner == null) FindInPage(); else MoveFind(false); }
            else if (key == Key.F11) ToggleFullscreen();
            else if (key == Key.F5) ReloadPage();
            else if (key == Key.Escape && extensionPopup is not null) CloseExtensionPopup();
            else if (key == Key.Escape && fullscreen) ToggleFullscreen();
            else return false;
            return true;
        }
        if (modifiers == ModifierKeys.Alt && key is Key.Left or Key.Right)
        {
            if (key == Key.Left && CurrentCore() is { CanGoBack: true } prev) prev.GoBack();
            else if (key == Key.Right && CurrentCore() is { CanGoForward: true } next) next.GoForward();
            return true;
        }
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (key)
            {
                case Key.L: if (comparison == null) ShowSplitPicker(); else SwapPanes(); break;
                case Key.P: ShowPalette(); break;
                case Key.U: ShowTabCleanup(); break;
                case Key.B: if (!isPrivate) OpenLibraryPlus(false); break;
                case Key.E: ShowDockTool("day"); break;
                case Key.S: CapturePage(); break;
                case Key.Y: ShowDockTool("notes"); break;
                case Key.N: new BrowserWindow(true).Show(); break;
                case Key.M: ShowPerformance(); break;
                case Key.T: ReopenTab(); break;
                case Key.K: if (focused is { } source) DuplicateTab(source); break;
                case Key.Tab: CycleTab(-1); break;
                default: return false;
            }
            return true;
        }
        if (modifiers != ModifierKeys.Control) return false;
        switch (key)
        {
            case Key.T: NewTab(); break;
            case Key.W: if (focused is not null) CloseTab(focused); break;
            case Key.L: FocusChromeAddress(); break;
            case Key.F: FindInPage(); break;
            case Key.R: ReloadPage(); break;
            case Key.M: if (focused != null) ToggleAudio(focused); break;
            case Key.D: Bookmark(); break;
            case Key.H: ShowLibrary("History"); break;
            case Key.J: ShowDownloads(); break;
            case Key.OemPlus:
            case Key.Add: Zoom(.1); break;
            case Key.OemMinus:
            case Key.Subtract: Zoom(-.1); break;
            case Key.D0: ResetZoom(); break;
            case Key.Tab: CycleTab(1); break;
            case >= Key.D1 and <= Key.D9:
                var peers = tabs.Where(tab => tab.Data.Workspace == workspace);
                var target = key == Key.D9 ? peers.LastOrDefault() : peers.ElementAtOrDefault(key - Key.D1);
                if (target is not null) SelectTab(target);
                break;
            default: return false;
        }
        return true;
    }

    private void CycleTab(int direction)
    {
        var peers = tabs.Where(tab => tab.Data.Workspace == workspace).ToArray();
        if (peers.Length > 1) SelectTab(peers[(Array.IndexOf(peers, active) + direction + peers.Length) % peers.Length]);
    }

    private void ShowBrowserMenu(Button anchor)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = anchor, Placement = PlacementMode.Relative,
            Width = 320, HorizontalOffset = anchor.ActualWidth - 320, VerticalOffset = anchor.ActualHeight
        };
        menu.Items.Add(Item("New private window", () => new BrowserWindow(true).Show(), "Ctrl+Shift+N"));
        menu.Items.Add(Item("Command palette and tab search", ShowPalette, "Ctrl+Shift+P"));
        menu.Items.Add(Item("Recently closed tabs", ShowRecentlyClosed));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Bookmarks", () => ShowLibrary("Bookmarks")));
        menu.Items.Add(Item("History", () => ShowLibrary("History"), "Ctrl+H"));
        menu.Items.Add(Item("Downloads", ShowDownloads, "Ctrl+J"));
        menu.Items.Add(Item("Extensions", OpenExtensionStore));
        menu.Items.Add(Item("Reading list", () => ShowLibrary("Reading list")));
        menu.Items.Add(Item("Reader view", ReaderView));
        menu.Items.Add(Item("Find in page", FindInPage, "Ctrl+F"));
        menu.Items.Add(Item("Zoom in", () => Zoom(.1), "Ctrl++"));
        menu.Items.Add(Item("Zoom out", () => Zoom(-.1), "Ctrl+-"));
        menu.Items.Add(Item("Fullscreen", ToggleFullscreen, "F11"));
        menu.Items.Add(new Separator());
        if (comparison is not null) menu.Items.Add(Item("Close Split View", CloseComparison));
        menu.Items.Add(Item("Site controls", ShowSiteControls));
        menu.Items.Add(Item("Media controls", ShowMedia));
        menu.Items.Add(Item("Session snapshots", ShowSnapshots));
        menu.Items.Add(Item("Performance", ShowPerformance, "Ctrl+Shift+M"));
        menu.Items.Add(Item("Settings", () => ShowSettings()));
        if (!isPrivate) menu.Items.Add(Item("Passwords and passkeys", ShowCredentials));
        menu.Items.Add(Item("Check for updates", CheckForUpdates));
        menu.Items.Add(Item("Help and page map", ShowPageMap));
        menu.Items.Add(Item("About Luxi Browser", ShowAbout));
        anchor.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private static string RuntimeVersion()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { return "runtime unavailable"; }
    }

    private Window PanelWindow(string title, FrameworkElement content, double width = 520, double height = 385)
    {
        var window = new Window
        {
            Title = title + " · Luxi Browser", Owner = this, Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = width, Height = height,
            MinWidth = Math.Min(width, 360), MinHeight = Math.Min(height, 240), ShowInTaskbar = false,
            FontFamily = FontFamily, FontSize = FontSize, UseLayoutRounding = true
        };
        window.SetResourceReference(BackgroundProperty, "Surface");
        window.SetResourceReference(ForegroundProperty, "Ink");
        window.Resources["Accent"] = FindResource("Accent");
        StyleCaption(window);
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            window.Close();
        };
        if (height < 240)
        {
            window.Content = content;
            return window;
        }

        var page = new DockPanel();
        var heading = new Border
        {
            Child = new TextBlock { Text = title, FontSize = 25, FontWeight = FontWeights.SemiBold },
            Padding = new Thickness(20, 15, 20, 12), BorderThickness = new Thickness(0, 0, 0, 1)
        };
        heading.SetResourceReference(Border.BorderBrushProperty, "Line");
        DockPanel.SetDock(heading, Dock.Top);
        page.Children.Add(heading);
        page.Children.Add(content);
        window.Content = page;
        return window;
    }

    private void ShowAbout()
    {
        string version = typeof(App).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().First().InformationalVersion.Split('+')[0];
        if (htmlChrome)
        {
            ShowActions("About Luxi Browser", [new("Check for updates", "", CheckForUpdates), new("Open page map", "", ShowPageMap)],
                $"Version {version} · Microsoft Edge WebView2 {RuntimeVersion()}");
            return;
        }
        var details = new StackPanel { Margin = new Thickness(20) };
        var mark = LuxiMark(36);
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        details.Children.Add(mark);
        details.Children.Add(new TextBlock { Text = "Version " + version, Margin = new Thickness(0, 14, 0, 5) });
        var runtime = new TextBlock { Text = "Microsoft Edge WebView2 " + RuntimeVersion(), TextWrapping = TextWrapping.Wrap };
        runtime.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        details.Children.Add(runtime);
        var map = MakeButton("Open page map", ShowPageMap);
        map.HorizontalAlignment = HorizontalAlignment.Left;
        map.Margin = new Thickness(0, 15, 0, 0);
        details.Children.Add(map);
        details.Children.Add(MakeButton("Check for updates", CheckForUpdates));
        PanelWindow("About Luxi Browser", details, 440, 294).Show();
    }

    private void ShowPageMap()
    {
        var pages = new List<ActionRow>
        {
            new("Speed Dial", "Ctrl+T · Start typing immediately", () => NewTab()),
            new("Recently closed tabs", "Choose a tab to restore", ShowRecentlyClosed),
            new("Keyboard shortcuts", "Tab switching, search and actions", ShowKeyboardGuide),
            new("Command palette", "Toolbar search · Ctrl+Shift+P · Tabs, bookmarks and actions", ShowPalette),
            new("Workspaces", "Workspace picker · Switch, add or rename", ShowWorkspaces),
            new("Bookmarks", "Sidebar · Search bookmarks or add a shortcut", () => ShowLibrary("Bookmarks")),
            new("History", "Sidebar · Ctrl+H · Recent pages", () => ShowLibrary("History")),
            new("Downloads", "Sidebar · Ctrl+J · Progress and cancellation", ShowDownloads),
            new("Reading list", "Sidebar · Saved articles and unread status", () => ShowLibrary("Reading list")),
            new("Reader view", "Browser menu · Open on a compatible article", ReaderView),
            new("Find in page", "Browser menu · Ctrl+F", FindInPage),
            new("Site controls", "Browser menu · Resource rules and permission reset", ShowSiteControls),
            new("Media controls", "Browser menu · Mute and picture-in-picture", ShowMedia),
            new("Performance", "Sidebar · Ctrl+Shift+M · RAM, CPU and tab lifecycle", ShowPerformance),
            new("Private browsing", "Browser menu · Ctrl+Shift+N", () => new BrowserWindow(true).Show()),
            new("About Luxi Browser", "Browser menu · Browser and runtime version", ShowAbout)
        };
        if (!isPrivate)
        {
            pages.Add(new("Session snapshots", "Browser menu · Save and restore workspace tabs", ShowSnapshots));
            pages.Add(new("Settings", "Sidebar · Appearance, memory, startup, import and export", () => ShowSettings()));
        }
        ShowActions("Page map", pages, "Use a tab’s right-click menu for Split View, pinning, workspace moves and resource controls. Use a web link’s right-click menu for Quick Compare.");
    }

    private void MoveDial(Link link, int step)
    {
        int index = library.Bookmarks.IndexOf(link);
        if (index < 0 || index + step < 0 || index + step >= library.Bookmarks.Count) return;
        library.Bookmarks.RemoveAt(index);
        library.Bookmarks.Insert(index + step, link);
        Changed();
        UpdateHost();
    }

    private string? Prompt(string title, string caption, string initial = "")
    {
        if (htmlChrome) return PromptInChrome(title, caption, initial);
        var stack = new StackPanel { Margin = new Thickness(16) };
        stack.Children.Add(new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var input = new TextBox { Text = initial, MinHeight = 34 };
        stack.Children.Add(input);
        var window = PanelWindow(title, stack, 440, 185);
        window.MinHeight = 165;
        var accept = MakeButton("OK", () => window.DialogResult = true);
        accept.IsDefault = true;
        accept.HorizontalAlignment = HorizontalAlignment.Right;
        stack.Children.Add(accept);
        window.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return window.ShowDialog() == true ? input.Text.Trim() : null;
    }

    private void AddShortcut()
    {
        string? raw = Prompt("Add shortcut", "Web address");
        if (string.IsNullOrWhiteSpace(raw)) return;
        string? url = Resolve(raw);
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        string? label = Prompt("Add shortcut", "Shortcut name", uri.Host);
        if (string.IsNullOrWhiteSpace(label)) return;
        library.Bookmarks.RemoveAll(link => link.Url == url);
        library.Bookmarks.Add(new Link(label, url));
        Changed();
        UpdateHost();
    }

    private void Bookmark()
    {
        if (isPrivate || focused is not { Data.Url.Length: > 0 } tab) return;
        SaveLink(new Link(tab.Data.Title, tab.Data.Url), reading: false);
    }

    private sealed record ActionRow(string Title, string Detail, Action Run, Action? Options = null, string Kind = "command")
    {
        public override string ToString() => string.IsNullOrEmpty(Detail) ? Title : Title + "   ·   " + Detail;
    }

    private void ShowActions(string title, IEnumerable<ActionRow> source, string? help = null)
    {
        var rows = source.ToArray();
        if (htmlChrome)
        {
            if (chromePanel?.Title == title) CloseChromePanel();
            else DisplayChromePanel(title, rows, help);
            return;
        }
        var stack = new DockPanel { Margin = new Thickness(13) };
        var search = new TextBox { MinHeight = 36 };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search " + title);
        var searchField = SearchField(search, title == "Command palette" ? "Search tabs, bookmarks and actions" : "Search " + title.ToLowerInvariant(), "\uE721");
        searchField.Margin = new Thickness(0, 0, 0, 9);
        DockPanel.SetDock(searchField, Dock.Top);
        stack.Children.Add(searchField);
        if (help is not null)
        {
            var guide = new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 9) };
            guide.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            DockPanel.SetDock(guide, Dock.Top);
            stack.Children.Add(guide);
        }
        var empty = new TextBlock { Text = "No matching results", Margin = new Thickness(10), Visibility = Visibility.Collapsed };
        empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        DockPanel.SetDock(empty, Dock.Bottom);
        stack.Children.Add(empty);
        var results = new ListBox();
        var template = new DataTemplate(typeof(ActionRow));
        var entry = new FrameworkElementFactory(typeof(StackPanel));
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ActionRow.Title)));
        name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        entry.AppendChild(name);
        var detail = new FrameworkElementFactory(typeof(TextBlock));
        detail.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ActionRow.Detail)));
        detail.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        detail.SetValue(TextBlock.FontSizeProperty, 11d);
        detail.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        entry.AppendChild(detail);
        template.VisualTree = entry;
        results.ItemTemplate = template;
        results.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        stack.Children.Add(results);
        bool inDrawer = CanDockDrawer && title is ("Workspaces" or "Bookmarks" or "History" or "Reading list" or "Page map");
        var window = inDrawer ? null : PanelWindow(title, stack, 650, 420);
        void Refresh()
        {
            results.ItemsSource = rows.Where(row => Matches(search.Text, row.Title, row.Detail)).ToArray();
            results.SelectedIndex = results.Items.Count > 0 ? 0 : -1;
            empty.Visibility = results.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        void Run()
        {
            if (results.SelectedItem is not ActionRow row) return;
            if (window is null) CloseDrawer();
            else window.Close();
            row.Run();
        }
        search.TextChanged += (_, _) => Refresh();
        (window as UIElement ?? stack).PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && inDrawer) { e.Handled = true; CloseDrawer(); }
            else if (e.Key == Key.Enter) { e.Handled = true; Run(); }
            else if (search.IsFocused && (e.Key == Key.Down || e.Key == Key.Up) && results.Items.Count > 0)
            {
                results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, results.Items.Count - 1);
                results.ScrollIntoView(results.SelectedItem);
                e.Handled = true;
            }
        };
        results.MouseDoubleClick += (_, _) => Run();
        Refresh();
        stack.Loaded += (_, _) => search.Focus();
        if (window is null) ShowDrawer(title, stack);
        else window.Show();
    }

    private void ShowPalette()
    {
        var actions = new List<ActionRow>
        {
            new("New tab", "Ctrl+T", () => NewTab()),
            new("My day", "Ctrl+Shift+E", () => ShowDockTool("day")),
            new("Clean up tabs", "Ctrl+Shift+U", ShowTabCleanup),
            new("Undo last tab cleanup", "Restore closed tabs or undo a move", UndoTabCleanup),
            new("Tab Atlas", "Ctrl+Shift+A", ToggleAtlas),
            new("Search tabs", "Ctrl+Shift+Space", ToggleSwitcher),
            new("Notes", "Ctrl+Shift+Y", () => ShowDockTool("notes")),
            new("Focus timer", "Ambient sounds", () => ShowDockTool("focus")),
            new("Customize Speed Dial", "Scenes, colour and clock", () => ShowDockTool("customize")),
            new("New private window", "Ctrl+Shift+N", () => new BrowserWindow(true).Show()),
            new("Reopen closed tab", "Ctrl+Shift+T", ReopenTab),
            new("Recently closed tabs", "Choose a tab to restore", ShowRecentlyClosed),
            new("Keyboard shortcuts", "Tab switching and search", ShowKeyboardGuide),
            new("Downloads", "Ctrl+J", ShowDownloads),
            new("History", "Ctrl+H", () => ShowLibrary("History")),
            new("Check for updates", "GitHub Releases", CheckForUpdates),
            new(comparison is null ? "Open Split View" : "Close Split View", "", ShowSplitPicker),
            new("Media controls", "", ShowMedia),
            new("Find in page", "Ctrl+F", FindInPage), new("Performance", "Ctrl+Shift+M", ShowPerformance),
            new("Extensions", "", OpenExtensionStore),
            new("Workspaces", "", ShowWorkspaces),
            new("Page map", "", ShowPageMap)
        };
        if (comparison != null)
        {
            actions.Add(new("Swap split panes", "Ctrl+Shift+L", SwapPanes));
            actions.Add(new("Balance split panes", "Equal widths", () => { splitRatio = .5; UpdateHost(); }));
        }
        if (focused is { } current)
        {
            actions.Add(new("Duplicate tab", "Ctrl+Shift+K", () => DuplicateTab(current)));
            actions.Add(new("Copy tab link", "", () => CopyTabLink(current)));
        }
        if (CurrentCore() is not null)
        {
            actions.Add(new(CurrentCore()!.IsMuted ? "Unmute tab" : "Mute tab", "Ctrl+M", () => { if (focused != null) ToggleAudio(focused); }));
            actions.Add(new("Capture page", "Ctrl+Shift+S", CapturePage));
            actions.Add(new("Copy clean link", "Remove tracking tags", CopyCleanLink));
            actions.Add(new("Copy as Markdown", "Title and URL", CopyMarkdownLink));
            actions.Add(new("Reader view", "", ReaderView));
            actions.Add(new("Reset zoom", "Ctrl+0", ResetZoom));
            if (!isPrivate) actions.Add(new("Save to reading list", "", SaveReading));
        }
        if (!isPrivate) actions.AddRange([
            new("Organize saved pages", "Ctrl+Shift+B", () => OpenLibraryPlus(false)),
            new("Account", "Saved logins and devices", ShowAccounts),
            new("VPN and proxy", "Connection settings", () => NetworkPanel()),
            new("Bookmarks", "", () => ShowLibrary("Bookmarks")),
            new("Reading list", "", () => ShowLibrary("Reading list")),
            new("Session snapshots", "", ShowSnapshots),
            new("Manage snapshots", "Rename or delete", ShowSnapshotManager),
            new("Passwords and passkeys", "", ShowCredentials),
            new("Appearance settings", "", () => ShowSettings("appearance")),
            new("Memory settings", "", () => ShowSettings("memory")),
            new("Startup settings", "", () => ShowSettings("startup"))
        ]);
        actions.AddRange(tabs.Select(tab => new ActionRow(tab.Data.Title, tab.Data.Workspace + " · " + tab.Data.Url, () => SelectTab(tab), Kind: "tab")));
        if (!isPrivate)
        {
            foreach (var (links, kind) in new[] { (library.Bookmarks, "bookmark"), (library.Reading, "reading"), (library.History, "history") })
                actions.AddRange(links.DistinctBy(link => link.Url).Take(kind == "history" ? 500 : 2000)
                    .Select(link => new ActionRow(link.Title, link.Url, () => NewTab(link.Url), Kind: kind)));
        }
        ShowActions("Command palette", actions);
    }

    private void ShowLibrary(string name, string? notice = null)
    {
        if (name != "History")
        {
            ShowSavedLinks(reading: name == "Reading list");
            return;
        }
        var rows = new List<ActionRow> { new("Recently closed", "", ShowRecentlyClosed) };
        if (!isPrivate)
        {
            rows.Add(new("Clear search history", "", ClearSearchHistory));
            rows.Add(new("Clear browsing history", "", () => ClearHistory(searchOnly: false)));
            rows.AddRange(library.History.Select(link => new ActionRow(link.Title, link.Url, () => NewTab(link.Url))));
        }
        if (notice is not null && htmlChrome) DisplayChromePanel(name, rows, notice);
        else ShowActions(name, rows, notice ?? (library.History.Count == 0 ? "No browsing history." : null));
    }

    private void SaveReading()
    {
        if (focused is not { Data.Url.Length: > 0 } tab || isPrivate) return;
        SaveLink(new Link(tab.Data.Title, tab.Data.Url), reading: true);
    }

    private void ShowWorkspaces()
    {
        var rows = workspaces.Select(name => new ActionRow(name, $"{tabs.Count(t => t.Data.Workspace == name)} tabs", () => SwitchWorkspace(name))).ToList();
        rows.Insert(0, new("New workspace", "", AddWorkspace));
        rows.Insert(1, new("Rename current workspace", workspace, () =>
        {
            string? name = Prompt("Rename workspace", "Workspace name", workspace);
            if (string.IsNullOrWhiteSpace(name) || workspaces.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
            workspaces[workspaces.IndexOf(workspace)] = name;
            foreach (var tab in tabs.Where(tab => tab.Data.Workspace == workspace)) tab.Data.Workspace = name;
            foreach (var record in closedTabs.Where(t => t.Workspace == workspace)) record.Workspace = name;
            workspace = name;
            RefreshTabs();
            Changed();
        }));
        ShowActions("Workspaces", rows);
    }

    private void ShowSnapshots()
    {
        if (isPrivate) return;
        var rows = library.Snapshots.Select(snapshot => new ActionRow(snapshot.Name, $"{snapshot.Tabs.Count} tabs", () =>
            ShowActions("Open snapshot", [
                new("New workspace", snapshot.Name, () => RestoreSnapshot(snapshot, true)),
                new("Current workspace", workspace, () => RestoreSnapshot(snapshot, false))
            ]))).ToList();
        void RestoreSnapshot(Snapshot snapshot, bool separate)
        {
            if (snapshot.Tabs.Count == 0) return;
            if (separate)
            {
                string name = snapshot.Name;
                int suffix = 2;
                while (workspaces.Contains(name)) name = snapshot.Name + " " + suffix++;
                workspaces.Add(name);
                workspace = name;
                comparison = null;
            }
            BrowserTab? first = null;
            foreach (var record in snapshot.Tabs)
            {
                var cloned = Clone(record);
                cloned.Workspace = workspace;
                var tab = new BrowserTab(cloned);
                tabs.Add(tab);
                first ??= tab;
            }
            if (first is not null) SelectTab(first);
        }
        rows.Insert(0, new("Save current workspace", workspace, () =>
        {
            var name = Prompt("Save snapshot", "Snapshot name", workspace);
            if (string.IsNullOrWhiteSpace(name)) return;
            library.Snapshots.RemoveAll(snapshot => snapshot.Name == name);
            library.Snapshots.Add(new Snapshot(name, tabs.Where(t => t.Data.Workspace == workspace).Select(t => Clone(t.Data)).ToList()));
            Changed();
        }));
        ShowActions("Session snapshots", rows);
    }

    private static TabRecord Clone(TabRecord record) =>
        JsonSerializer.Deserialize<TabRecord>(JsonSerializer.Serialize(record, BrowserStore.Json), BrowserStore.Json)!;


    private void ResetZoom()
    {
        if (focused?.View is { } view) view.ZoomFactor = 1;
    }

    private void Zoom(double step)
    {
        if (focused?.View is { } view)
        {
            view.ZoomFactor = Math.Clamp(view.ZoomFactor + step, .25, 5);
            status.Text = "Zoom · " + view.ZoomFactor.ToString("P0");
        }
    }

    private async void ReaderView()
    {
        var core = CurrentCore();
        if (core is null) return;
        try
        {
            const string extract = """
                (() => {
                  const article = document.querySelector('article') || document.querySelector('main') || document.querySelector('[role=main]');
                  if (!article) return '';
                  return Array.from(article.querySelectorAll('h1,h2,h3,p,blockquote,li'))
                    .map(node => node.innerText.trim()).filter(Boolean).join('\n\n').slice(0,150000);
                })()
                """;
            string? text = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(extract));
            if (string.IsNullOrWhiteSpace(text) || text.Length < 180)
            {
                status.Text = "Reader view could not extract enough article text.";
                return;
            }
            if (htmlChrome)
            {
                if (CurrentCore() == core) SendChrome(new { type = "reader", title = focused?.Data.Title ?? "Reader view", text });
                return;
            }
            var page = new DockPanel { Margin = new Thickness(18) };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            var article = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 18, MaxWidth = 680, LineHeight = 29 };
            tools.Children.Add(MakeButton("A−", () => article.FontSize = Math.Max(12, article.FontSize - 1)));
            tools.Children.Add(MakeButton("A+", () => article.FontSize = Math.Min(32, article.FontSize + 1)));
            tools.Children.Add(MakeButton("Line width", () => article.MaxWidth = article.MaxWidth == 680 ? 500 : 680));
            tools.Children.Add(MakeButton("Save to reading list", SaveReading));
            DockPanel.SetDock(tools, Dock.Top);
            page.Children.Add(tools);
            page.Children.Add(new ScrollViewer { Content = article, Margin = new Thickness(0, 12, 0, 0) });
            var window = PanelWindow("Reader view", page, 830, 640);
            tools.Children.Add(MakeButton("Original page", window.Close));
            window.Show();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or System.Runtime.InteropServices.COMException)
        { status.Text = "Reader view is unavailable for this page."; }
    }

    private void ShowMedia()
    {
        var rows = tabs.Where(t => t.View?.CoreWebView2?.IsDocumentPlayingAudio == true)
            .Select(tab => new ActionRow(tab.Data.Title, "Playing audio", () => SelectTab(tab))).ToList();
        if (focused is { View.CoreWebView2: { } core })
        {
            rows.Insert(0, new(core.IsMuted ? "Unmute current tab" : "Mute current tab", "", () => core.IsMuted = !core.IsMuted));
            rows.Insert(0, new("Picture-in-picture", "Use the page’s video controls if the site requires a click", () =>
            {
                _ = core.ExecuteScriptAsync("document.querySelector('video')?.requestPictureInPicture?.().catch(() => {})");
            }));
        }
        ShowActions("Media controls", rows);
    }

    private void ShowSiteControls()
    {
        if (focused is not { } tab || !Uri.TryCreate(tab.Data.Url, UriKind.Absolute, out var uri)) return;
        var rows = Enum.GetValues<ResourceMode>().Select(mode => new ActionRow(ModeName(mode), "Site resource mode", () =>
        {
            if (mode == ResourceMode.Default) library.SiteModes.Remove(uri.IdnHost);
            else library.SiteModes[uri.IdnHost] = mode;
            foreach (var matching in tabs.Where(t => Uri.TryCreate(t.Data.Url, UriKind.Absolute, out var address) && address.IdnHost == uri.IdnHost))
                UpdateProtection(matching);
        })).ToList();
        if (tab.View?.CoreWebView2 is { } core)
        {
            if (uri.Scheme == "https")
            {
                foreach (var choice in new[] { CoreWebView2PermissionState.Allow, CoreWebView2PermissionState.Deny, CoreWebView2PermissionState.Default })
                {
                    var label = choice == CoreWebView2PermissionState.Default ? "Ask again" : choice == CoreWebView2PermissionState.Allow ? "Allow" : "Block";
                    rows.Add(new("Notifications · " + label, SiteOrigin(uri.AbsoluteUri), async () =>
                    {
                        try
                        {
                            await core.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications, SiteOrigin(uri.AbsoluteUri), choice);
                            SetNotificationOrigin(SiteOrigin(uri.AbsoluteUri), choice == CoreWebView2PermissionState.Allow);
                            status.Text = "Notifications · " + label + " · Reload the page";
                        }
                        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                        { status.Text = "Could not change notification settings."; }
                    }));
                }
            }
            rows.Add(new("Reset site permissions", uri.GetLeftPart(UriPartial.Authority), async () =>
            {
                try
                {
                    string origin = uri.GetLeftPart(UriPartial.Authority);
                    foreach (var setting in await core.Profile.GetNonDefaultPermissionSettingsAsync())
                        if (string.Equals(SiteOrigin(setting.PermissionOrigin), SiteOrigin(origin), StringComparison.OrdinalIgnoreCase))
                            await core.Profile.SetPermissionStateAsync(setting.PermissionKind, origin, CoreWebView2PermissionState.Default);
                    SetNotificationOrigin(SiteOrigin(origin), false);
                    status.Text = "Permissions reset · " + uri.IdnHost;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                { status.Text = "Site permissions could not be reset."; }
            }));
        }
        ShowActions(uri.IdnHost, rows);
    }

    private void ShowSplitPicker()
    {
        if (comparison is not null)
        {
            CloseComparison();
            return;
        }

        var choices = tabs.Where(tab => tab != active && tab.Data.Workspace == workspace)
            .Select(tab => new ActionRow(tab.Data.Title, tab.Data.Url, () => OpenComparison(tab))).ToList();
        choices.Insert(0, new("New tab in Split View", "", () => OpenComparison(NewTab("", false))));
        ShowActions("Split View", choices);
    }

    private void ShowPerformance()
    {
        if (htmlChrome && chromePanel?.Title == "Performance") { CloseChromePanel(); return; }
        var panel = new DockPanel { Margin = new Thickness(14) };
        var summary = new TextBlock { FontSize = 15, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(summary, Dock.Top);
        panel.Children.Add(summary);
        var details = new ListBox();
        panel.Children.Add(details);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        var previous = new Dictionary<int, TimeSpan>();
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed;
        void Sample()
        {
            var pids = new HashSet<int> { Environment.ProcessId };
            foreach (var env in Application.Current.Windows.OfType<BrowserWindow>()
                .SelectMany(window => window.knownEnvironments).Distinct())
            {
                try { foreach (var process in env.GetProcessInfos()) pids.Add(process.ProcessId); }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            }
            long workingSet = 0;
            double cpuTime = 0;
            var current = new Dictionary<int, TimeSpan>();
            foreach (int pid in pids)
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    workingSet += process.WorkingSet64;
                    var cpu = process.TotalProcessorTime;
                    current[pid] = cpu;
                    if (previous.TryGetValue(pid, out var old)) cpuTime += Math.Max(0, (cpu - old).TotalSeconds);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            double seconds = (clock.Elapsed - last).TotalSeconds;
            string cpuLabel = previous.Count == 0 ? "Sampling CPU…" : (cpuTime / Math.Max(seconds, .001) / Environment.ProcessorCount).ToString("P2") + " CPU";
            previous = current;
            last = clock.Elapsed;
            if (htmlChrome)
            {
                var rows = tabs.Select(t => new ActionRow(t.Data.Title, Describe(t), () => SelectTab(t))).ToArray();
                DisplayChromePanel("Performance", rows,
                    $"{tabs.Count(t => t.State == ViewState.Live)} live views · cap {preferences.LiveCap} · {tabs.Count(IsProtected)} protected",
                    live: true, metrics: $"RAM {workingSet / 1048576d:N0} MiB · {cpuLabel}");
                return;
            }
            summary.Text = $"{workingSet / 1048576d:N0} MiB working set · {cpuLabel}\n"
                + $"{tabs.Count(t => t.State == ViewState.Live)} live · {tabs.Count(t => t.State == ViewState.Suspended)} suspended · "
                + $"{tabs.Count(t => t.State == ViewState.Unloaded && t.Data.Url.Length > 0)} unloaded · "
                + $"{tabs.Count(t => t.State == ViewState.Restoring)} restoring\n"
                + $"Ordinary view soft cap {preferences.LiveCap} · {tabs.Count(IsProtected)} protected";
            details.ItemsSource = tabs.Select(t => $"{t.Data.Title} · {t.Data.Workspace} · {Describe(t)}").ToArray();
        }
        timer.Tick += (_, _) => Sample();
        if (htmlChrome)
        {
            Sample();
            chromePanelClosed = timer.Stop;
            timer.Start();
            return;
        }
        if (!ShowFeaturePanel("Performance", panel, timer.Stop)) return;
        Sample();
        timer.Start();
    }
}
