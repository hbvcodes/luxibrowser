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
        menu.Items.Add(Item(tab.Data.Pinned ? "Unpin tab" : "Pin tab", () =>
        {
            tab.Data.Pinned = !tab.Data.Pinned;
            if (tab.Data.Pinned) { tabs.Remove(tab); tabs.Insert(0, tab); }
            RefreshTabs();
            Changed();
        }));
        if (tab != active) menu.Items.Add(Item("Open in Split View", () => OpenComparison(tab)));
        if (tab == comparison) menu.Items.Add(Item("Close Split View", CloseComparison));
        var move = new MenuItem { Header = "Move to workspace" };
        foreach (string name in workspaces.Where(name => name != tab.Data.Workspace))
            move.Items.Add(Item(name, () =>
            {
                tab.Data.Workspace = name;
                if (IsForeground(tab)) SelectTab(tab);
                else { RefreshTabs(); Changed(); }
            }));
        if (move.HasItems) menu.Items.Add(move);
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Tab resources", IsEnabled = false });
        var keep = Item("Keep running in background", () =>
        {
            tab.Data.KeepRunning = !tab.Data.KeepRunning;
            UpdateProtection(tab);
        });
        keep.IsCheckable = true;
        keep.IsChecked = tab.Data.KeepRunning;
        menu.Items.Add(keep);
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
        menu.Items.Add(modes);
        var unload = Item("Unload tab", () => ManualUnload(tab));
        unload.IsEnabled = tab.View is not null;
        menu.Items.Add(unload);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Close tab", () => CloseTab(tab), "Ctrl+W"));
        return menu;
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
        ModifierKeys modifiers = Keyboard.Modifiers;
        if (!HandleShortcut(e.Key == Key.System ? e.SystemKey : e.Key, modifiers)) return;
        e.Handled = true;
    }

    private bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.None)
        {
            if (key == Key.F11) ToggleFullscreen();
            else if (key == Key.F5) CurrentCore()?.Reload();
            else if (key == Key.Escape && fullscreen) ToggleFullscreen();
            else return false;
            return true;
        }
        if (modifiers == ModifierKeys.Alt && key is Key.Left or Key.Right)
        {
            if (key == Key.Left) CurrentCore()?.GoBack();
            else CurrentCore()?.GoForward();
            return true;
        }
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (key)
            {
                case Key.P: ShowPalette(); break;
                case Key.N: new BrowserWindow(true).Show(); break;
                case Key.M: ShowPerformance(); break;
                case Key.T: ReopenTab(); break;
                default: return false;
            }
            return true;
        }
        if (modifiers != ModifierKeys.Control) return false;
        switch (key)
        {
            case Key.T: NewTab(); address.Focus(); break;
            case Key.W: if (focused is not null) CloseTab(focused); break;
            case Key.L: address.Focus(); address.SelectAll(); break;
            case Key.F: FindInPage(); break;
            case Key.D: Bookmark(); break;
            case Key.H: ShowLibrary("History"); break;
            case Key.J: ShowDownloads(); break;
            case Key.OemPlus:
            case Key.Add: Zoom(.1); break;
            case Key.OemMinus:
            case Key.Subtract: Zoom(-.1); break;
            case Key.D0: if (focused?.View is { } view) view.ZoomFactor = 1; break;
            case Key.Tab:
                var visible = tabs.Where(tab => tab.Data.Workspace == workspace).ToArray();
                if (visible.Length > 0) SelectTab(visible[(Array.IndexOf(visible, active) + 1) % visible.Length]);
                break;
            default: return false;
        }
        return true;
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
        menu.Items.Add(Item("Recently closed tab", ReopenTab, "Ctrl+Shift+T"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Bookmarks", () => ShowLibrary("Bookmarks")));
        menu.Items.Add(Item("History", () => ShowLibrary("History"), "Ctrl+H"));
        menu.Items.Add(Item("Downloads", ShowDownloads, "Ctrl+J"));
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
        menu.Items.Add(Item("About Luxi Browser", () => MessageBox.Show(this,
            "Luxi Browser 0.1.0-beta.1\nMicrosoft Edge WebView2 " + RuntimeVersion(),
            "About Luxi Browser", MessageBoxButton.OK)));
        anchor.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private static string RuntimeVersion()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { return "runtime unavailable"; }
    }

    private Window PanelWindow(string title, FrameworkElement content, double width = 520, double height = 385) => new()
    {
        Title = title + " · Luxi Browser",
        Owner = this,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Background = (Brush)FindResource("Surface"),
        Foreground = (Brush)FindResource("Ink"),
        Content = content,
        Width = width,
        Height = height,
        MinWidth = Math.Min(width, 360),
        MinHeight = 240,
        ShowInTaskbar = false
    };

    private FrameworkElement SpeedDial()
    {
        var items = new StackPanel { MaxWidth = 860, Margin = new Thickness(28, 40, 28, 35) };
        var logo = new Image { Source = Icon, Width = 58, Height = 58, Margin = new Thickness(0, 0, 0, 9) };
        items.Children.Add(logo);
        items.Children.Add(new TextBlock
        {
            Text = isPrivate ? "Private browsing" : "Speed Dial", FontSize = 30,
            FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 19)
        });
        var search = new TextBox { MaxWidth = 560, Height = 43, Margin = new Thickness(0, 0, 0, 25),
            ToolTip = "Search or enter a web address" };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search or enter a web address");
        var searchRow = new DockPanel { MaxWidth = 560 };
        var go = MakeButton("Search", () => Navigate(search.Text));
        go.Height = 43;
        go.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(go, Dock.Right);
        searchRow.Children.Add(go);
        searchRow.Children.Add(search);
        search.KeyDown += (_, e) => { if (e.Key == Key.Enter) Navigate(search.Text); };
        items.Children.Add(searchRow);
        if (!isPrivate)
        {
            var grid = new UniformGrid { Columns = Math.Clamp(preferences.DialColumns, 2, 8) };
            Link[] defaults = [new("Wikipedia", "https://www.wikipedia.org/"), new("Microsoft Learn", "https://learn.microsoft.com/"),
                new("GitHub", "https://github.com/"), new("OpenStreetMap", "https://www.openstreetmap.org/")];
            IEnumerable<Link> links = library.Bookmarks.Count == 0 ? defaults : library.Bookmarks.Take(48);
            foreach (var link in links)
            {
                var tile = MakeButton(link.Title, () => Navigate(link.Url), link.Url);
                tile.Content = new TextBlock { Text = link.Title, TextTrimming = TextTrimming.CharacterEllipsis };
                tile.Height = 56;
                tile.Margin = new Thickness(4);
                if (!defaults.Contains(link))
                {
                    tile.ContextMenu = new ContextMenu();
                    tile.ContextMenu.Items.Add(Item("Move earlier", () => MoveDial(link, -1)));
                    tile.ContextMenu.Items.Add(Item("Move later", () => MoveDial(link, 1)));
                    tile.ContextMenu.Items.Add(Item("Remove shortcut", () => { library.Bookmarks.Remove(link); Changed(); UpdateHost(); }));
                }
                grid.Children.Add(tile);
            }
            grid.Children.Add(MakeButton("+ Add shortcut", AddShortcut));
            items.Children.Add(grid);
        }
        else
        {
            items.Children.Add(new TextBlock { Text = "Pages you visit here stay out of Luxi’s history and session restore.",
                TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center });
        }
        var container = new Grid { Background = dialBrush is null ? ColorBrush("#181922") : dialBrush };
        if (dialBrush is not null) container.Children.Add(new Border { Background = ColorBrush("#C0181922") });
        container.Children.Add(new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        return container;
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
        if (library.Bookmarks.All(link => link.Url != tab.Data.Url))
            library.Bookmarks.Add(new Link(tab.Data.Title, tab.Data.Url));
        status.Text = "Bookmarked · " + tab.Data.Title;
        Changed();
    }

    private sealed record ActionRow(string Title, string Detail, Action Run)
    {
        public override string ToString() => string.IsNullOrEmpty(Detail) ? Title : Title + "   ·   " + Detail;
    }

    private void ShowActions(string title, IEnumerable<ActionRow> source)
    {
        var rows = source.ToArray();
        var stack = new DockPanel { Margin = new Thickness(13) };
        var search = new TextBox { MinHeight = 34, Margin = new Thickness(0, 0, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search " + title);
        DockPanel.SetDock(search, Dock.Top);
        stack.Children.Add(search);
        var results = new ListBox();
        stack.Children.Add(results);
        var window = PanelWindow(title, stack, 650, 420);
        void Refresh()
        {
            results.ItemsSource = rows.Where(row => Matches(search.Text, row.Title, row.Detail)).ToArray();
            results.SelectedIndex = results.Items.Count > 0 ? 0 : -1;
        }
        void Run()
        {
            if (results.SelectedItem is not ActionRow row) return;
            window.Close();
            row.Run();
        }
        search.TextChanged += (_, _) => Refresh();
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) window.Close();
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
        window.Loaded += (_, _) => search.Focus();
        window.Show();
    }

    private void ShowPalette()
    {
        var actions = new List<ActionRow>
        {
            new("New tab", "Ctrl+T", () => NewTab()),
            new("New private window", "Ctrl+Shift+N", () => new BrowserWindow(true).Show()),
            new("Reopen closed tab", "Ctrl+Shift+T", ReopenTab),
            new("Downloads", "Ctrl+J", ShowDownloads),
            new("Find in page", "Ctrl+F", FindInPage), new("Performance", "Ctrl+Shift+M", ShowPerformance),
            new("Workspaces", "", ShowWorkspaces), new("Appearance settings", "", () => ShowSettings("appearance")),
            new("Memory settings", "", () => ShowSettings("memory")), new("Startup settings", "", () => ShowSettings("startup"))
        };
        actions.AddRange(tabs.Select(tab => new ActionRow(tab.Data.Title, tab.Data.Workspace + " · " + tab.Data.Url, () => SelectTab(tab))));
        actions.AddRange(library.Bookmarks.Select(link => new ActionRow(link.Title, "Bookmark · " + link.Url, () => NewTab(link.Url))));
        ShowActions("Command palette", actions);
    }

    private void ShowLibrary(string name)
    {
        IEnumerable<Link> links = name switch { "Bookmarks" => library.Bookmarks, "History" => library.History, _ => library.Reading };
        var rows = links.Select(link => new ActionRow(
            name == "Reading list" && !library.ReadingRead.Contains(link.Url) ? "• " + link.Title : link.Title,
            link.Url, () =>
            {
                if (name == "Reading list") { library.ReadingRead.Add(link.Url); Changed(); }
                NewTab(link.Url);
            })).ToList();
        if (name == "Bookmarks" && !isPrivate) rows.Insert(0, new("Add shortcut", "", AddShortcut));
        if (name == "Reading list" && !isPrivate) rows.Insert(0, new("Save current page", "", SaveReading));
        ShowActions(name, rows);
    }

    private void SaveReading()
    {
        if (focused is not { Data.Url.Length: > 0 } tab || isPrivate) return;
        if (library.Reading.All(link => link.Url != tab.Data.Url)) library.Reading.Add(new Link(tab.Data.Title, tab.Data.Url));
        library.ReadingRead.Remove(tab.Data.Url);
        status.Text = "Saved to reading list · " + tab.Data.Title;
        Changed();
    }

    private void ShowWorkspaces()
    {
        var rows = workspaces.Select(name => new ActionRow(name, $"{tabs.Count(t => t.Data.Workspace == name)} tabs", () => SwitchWorkspace(name))).ToList();
        rows.Insert(0, new("New workspace", "", () =>
        {
            var name = Prompt("New workspace", "Workspace name");
            if (string.IsNullOrWhiteSpace(name) || workspaces.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
            workspaces.Add(name);
            SwitchWorkspace(name);
        }));
        rows.Insert(1, new("Rename current workspace", workspace, () =>
        {
            string? name = Prompt("Rename workspace", "Workspace name", workspace);
            if (string.IsNullOrWhiteSpace(name) || workspaces.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
            workspaces[workspaces.IndexOf(workspace)] = name;
            foreach (var tab in tabs.Where(tab => tab.Data.Workspace == workspace)) tab.Data.Workspace = name;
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
        {
            var answer = MessageBox.Show(this, "Open this snapshot in a separate workspace?", "Luxi Browser",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel || snapshot.Tabs.Count == 0) return;
            if (answer == MessageBoxResult.Yes)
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
        })).ToList();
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

    private async void FindInPage()
    {
        var core = CurrentCore();
        if (core is null) return;
        string? query = Prompt("Find in page", "Find text");
        if (string.IsNullOrEmpty(query)) return;
        try
        {
            var options = core.Environment.CreateFindOptions();
            options.FindTerm = query;
            await core.Find.StartAsync(options);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        { status.Text = "Find is unavailable for this page."; }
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

    private void ShowDownloads()
    {
        var stack = new StackPanel { Margin = new Thickness(13) };
        var window = PanelWindow("Downloads", new ScrollViewer { Content = stack });
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        void Update()
        {
            stack.Children.Clear();
            if (downloads.Count == 0) stack.Children.Add(new TextBlock { Text = "No downloads in this window." });
            foreach (var entry in downloads)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var operation = entry.Operation;
                if (operation is not null)
                {
                    var cancel = MakeButton("Cancel", operation.Cancel);
                    DockPanel.SetDock(cancel, Dock.Right);
                    row.Children.Add(cancel);
                }
                long bytes = operation?.BytesReceived ?? entry.Bytes;
                ulong? total = operation?.TotalBytesToReceive ?? entry.Total;
                string progress = total is > 0 ? (bytes / (double)total.Value).ToString("P0") : $"{bytes:N0} bytes";
                row.Children.Add(new TextBlock { Text = entry.File + " · " + entry.State + " · " + progress, TextWrapping = TextWrapping.Wrap });
                stack.Children.Add(row);
            }
        }
        timer.Tick += (_, _) => Update();
        window.Closed += (_, _) => timer.Stop();
        Update();
        timer.Start();
        window.Show();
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
            rows.Add(new("Reset site permissions", uri.GetLeftPart(UriPartial.Authority), async () =>
            {
                try
                {
                    string origin = uri.GetLeftPart(UriPartial.Authority);
                    foreach (var setting in await core.Profile.GetNonDefaultPermissionSettingsAsync())
                        if (string.Equals(setting.PermissionOrigin, origin, StringComparison.OrdinalIgnoreCase))
                            await core.Profile.SetPermissionStateAsync(setting.PermissionKind, origin, CoreWebView2PermissionState.Default);
                    status.Text = "Permissions reset · " + uri.IdnHost;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                { status.Text = "Site permissions could not be reset."; }
            }));
        ShowActions(uri.IdnHost, rows);
    }

    private void ShowPerformance()
    {
        var panel = new DockPanel { Margin = new Thickness(14) };
        var summary = new TextBlock { FontSize = 15, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(summary, Dock.Top);
        panel.Children.Add(summary);
        var details = new ListBox();
        panel.Children.Add(details);
        var window = PanelWindow("Performance", panel, 710, 450);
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
            summary.Text = $"{workingSet / 1048576d:N0} MiB working set · {cpuLabel}\n{tabs.Count(t => t.View is not null)} open views · ordinary soft cap {preferences.LiveCap} · {tabs.Count(IsProtected)} protected";
            details.ItemsSource = tabs.Select(t => $"{t.Data.Title} · {t.Data.Workspace} · {Describe(t)}").ToArray();
        }
        timer.Tick += (_, _) => Sample();
        window.Closed += (_, _) => timer.Stop();
        Sample();
        timer.Start();
        window.Show();
    }
}
