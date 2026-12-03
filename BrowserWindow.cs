using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Luxi;

public partial class BrowserWindow : Window
{
    private readonly bool isPrivate;
    private readonly Preferences preferences;
    private readonly LibraryData library;
    private readonly List<BrowserTab> tabs = [];
    private readonly List<string> workspaces;
    private readonly Grid shell = new();
    private readonly Grid layout = new();
    private readonly Grid viewport = new() { ClipToBounds = true };
    private readonly DockPanel chrome = new() { LastChildFill = true };
    private readonly StackPanel tabStrip = new();
    private readonly ScrollViewer tabScroll = new();
    private readonly TextBox address = new() { Height = 34 };
    private readonly TextBlock status = new() { Margin = new Thickness(12, 4, 12, 4), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button workspacePicker = new() { MinWidth = 110, Margin = new Thickness(3), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button back;
    private readonly Button forward;
    private readonly DispatcherTimer scheduler = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer autosave = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer suggestionsDelay = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly Popup suggestions = new() { StaysOpen = false, Placement = PlacementMode.Bottom };
    private readonly ListBox suggestionList = new() { MaxHeight = 250 };
    private readonly SemaphoreSlim writes = new(1);
    private readonly string profilePath;
    private readonly HashSet<CoreWebView2Environment> knownEnvironments = [];
    private Task<CoreWebView2Environment>? environment;
    private static Task<CoreWebView2Environment>? ordinaryEnvironment;
    private BrowserTab? active;
    private BrowserTab? comparison;
    private BrowserTab? focused;
    private BrowserTab? dragging;
    private Point dragOrigin;
    private string workspace;
    private bool updating;
    private bool sweeping;
    private bool closing;
    private bool canClose;
    private bool fullscreen;
    private bool fullscreenFromPage;
    private WindowState previousWindowState;
    private double splitRatio = 0.5;
    private ImageBrush? dialBrush;
    private ImageBrush? frameBrush;

    public BrowserWindow(bool isPrivate)
    {
        this.isPrivate = isPrivate;
        preferences = BrowserStore.Read<Preferences>("settings.json");
        library = isPrivate ? new() : BrowserStore.Read<LibraryData>("library.json");
        var session = isPrivate || !preferences.RestoreSession ? new SessionData() : BrowserStore.Read<SessionData>("session.json");
        workspaces = session.Workspaces.Count == 0 ? ["Main"] : session.Workspaces;
        workspace = workspaces.Contains(session.Workspace) ? session.Workspace : workspaces[0];
        tabs.AddRange(session.Tabs.Select(record => new BrowserTab(record)));
        profilePath = isPrivate ? Path.Combine(Path.GetTempPath(), "LuxiPrivate", Guid.NewGuid().ToString("N"))
            : Path.Combine(BrowserStore.Root, "WebView2");

        Title = isPrivate ? "Luxi Browser Beta · Private" : "Luxi Browser Beta";
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Luxi.ico"));
        Width = 1240;
        Height = 800;
        MinWidth = 560;
        MinHeight = 400;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Background = ColorBrush("#181922");
        SourceInitialized += (_, _) =>
        {
            if (SystemParameters.HighContrast) return;
            int enabled = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref enabled, sizeof(int));
        };
        Content = shell;
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shell.Children.Add(chrome);
        Grid.SetRow(layout, 1);
        shell.Children.Add(layout);
        status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        Grid.SetRow(status, 2);
        shell.Children.Add(status);

        var brand = new Image { Source = Icon, Width = 22, Height = 22, Margin = new Thickness(12, 0, 8, 0) };
        DockPanel.SetDock(brand, Dock.Left);
        chrome.Children.Add(brand);
        back = AddChrome("←", "Back", () => CurrentCore()?.GoBack());
        forward = AddChrome("→", "Forward", () => CurrentCore()?.GoForward());
        AddChrome("↻", "Reload", () => CurrentCore()?.Reload());
        AddChrome("⌂", "Home", () => Navigate(preferences.Homepage));
        var menuButton = AddChrome("☰", "Browser menu", () => { }, Dock.Right);
        menuButton.Click += (_, _) => ShowBrowserMenu(menuButton);
        AddChrome("★", "Bookmark this page", Bookmark, Dock.Right);
        AddChrome("⊞", "Workspaces", ShowWorkspaces, Dock.Right);
        AddChrome("+", "New tab", () => NewTab(), Dock.Right);
        address.Margin = new Thickness(6, 7, 6, 7);
        System.Windows.Automation.AutomationProperties.SetName(address, "Address and search");
        address.TextChanged += (_, _) =>
        {
            if (updating || !address.IsKeyboardFocusWithin) return;
            suggestionsDelay.Stop();
            suggestionsDelay.Start();
        };
        address.GotKeyboardFocus += (_, _) => address.SelectAll();
        address.PreviewKeyDown += AddressKeyDown;
        chrome.Children.Add(address);
        suggestions.PlacementTarget = address;
        suggestions.Child = suggestionList;
        suggestionList.PreviewMouseLeftButtonUp += (_, _) => AcceptSuggestion();
        suggestionList.DisplayMemberPath = nameof(Link.Title);
        suggestionList.SelectionChanged += (_, _) => suggestionList.ScrollIntoView(suggestionList.SelectedItem);

        workspacePicker.Click += (_, _) => ShowWorkspaces();
        tabScroll.Content = tabStrip;
        tabScroll.Focusable = false;
        scheduler.Tick += async (_, _) => await Sweep();
        autosave.Tick += async (_, _) => { autosave.Stop(); await Save(); };
        suggestionsDelay.Tick += (_, _) => { suggestionsDelay.Stop(); UpdateSuggestions(); };
        PreviewKeyDown += Shortcut;
        Closing += async (_, e) =>
        {
            if (canClose) return;
            e.Cancel = true;
            if (closing) return;
            closing = true;
            scheduler.Stop();
            autosave.Stop();
            suggestionsDelay.Stop();
            await Save();
            foreach (var tab in tabs.ToArray()) DisposeView(tab);
            canClose = true;
            if (isPrivate) await Task.Run(CleanPrivateProfile);
            Close();
        };
        ApplyAppearance();
        Loaded += (_, _) =>
        {
            var restored = tabs.ElementAtOrDefault(session.Selected);
            if (restored?.Data.Workspace != workspace) restored = tabs.FirstOrDefault(t => t.Data.Workspace == workspace);
            if (restored is null) NewTab(preferences.Homepage);
            else SelectTab(restored);
            if (preferences.RestoreProtected)
                foreach (var tab in tabs.Where(t => t != active && IsProtected(t))) _ = EnsureView(tab);
            scheduler.Start();
        };
    }

    public void OpenExternal(string url) => NewTab(url);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private Button AddChrome(string label, string hint, Action action, Dock dock = Dock.Left)
    {
        var button = MakeButton(label, action, hint);
        button.MinWidth = 34;
        DockPanel.SetDock(button, dock);
        chrome.Children.Add(button);
        return button;
    }

    private static Button MakeButton(string label, Action action, string? hint = null)
    {
        var button = new Button { Content = label, ToolTip = hint };
        System.Windows.Automation.AutomationProperties.SetName(button, hint ?? label);
        button.Click += (_, _) => action();
        return button;
    }

    private static SolidColorBrush ColorBrush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    private void ApplyAppearance()
    {
        if (!SystemParameters.HighContrast)
        {
            try { Resources["Accent"] = ColorBrush(preferences.Accent); }
            catch (FormatException) { Resources.Remove("Accent"); }
        }
        dialBrush = LoadWallpaper(preferences.DialWallpaper);
        frameBrush = LoadWallpaper(preferences.FrameWallpaper);
        shell.Background = frameBrush is null ? (Brush)FindResource("Surface") : frameBrush;
        chrome.Background = frameBrush is null ? Brushes.Transparent : ColorBrush("#E820212A");
        RebuildLayout();
        UpdateHost();
    }

    private ImageBrush? LoadWallpaper(string path)
    {
        if (SystemParameters.HighContrast || string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            using var stream = File.OpenRead(path);
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 1920;
            bitmap.EndInit();
            bitmap.Freeze();
            return new ImageBrush(bitmap)
            {
                Stretch = preferences.WallpaperFit switch { "Fit" => Stretch.Uniform, "Center" => Stretch.None, "Crop" => Stretch.UniformToFill, _ => Stretch.Fill }
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or InvalidOperationException)
        { return null; }
    }

    private void RebuildLayout()
    {
        layout.Children.Clear();
        layout.ColumnDefinitions.Clear();
        layout.RowDefinitions.Clear();
        var tabsDock = new DockPanel { LastChildFill = true, Margin = new Thickness(7, 3, 7, 3) };
        if (workspacePicker.Parent is Panel parent) parent.Children.Remove(workspacePicker);
        if (tabScroll.Parent is Panel scrollParent) scrollParent.Children.Remove(tabScroll);
        var vertical = preferences.VerticalTabs;
        tabStrip.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        tabScroll.HorizontalScrollBarVisibility = vertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        tabScroll.VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        DockPanel.SetDock(workspacePicker, vertical ? Dock.Top : Dock.Left);
        tabsDock.Children.Add(workspacePicker);
        tabsDock.Children.Add(tabScroll);
        tabsDock.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
        viewport.Background = ColorBrush("#12131B");
        Grid.SetColumn(viewport, 0);
        Grid.SetRow(viewport, 0);
        if (vertical)
        {
            int tabColumn = preferences.SidebarRight ? 1 : 0;
            for (int index = 0; index < 2; index++)
                layout.ColumnDefinitions.Add(new ColumnDefinition { Width = index == tabColumn
                    ? new GridLength(fullscreen ? 0 : Math.Clamp(preferences.SidebarWidth, 145, 350))
                    : new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(tabsDock, tabColumn);
            Grid.SetColumn(viewport, 1 - tabColumn);
        }
        else
        {
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(viewport, 1);
        }
        layout.Children.Add(tabsDock);
        layout.Children.Add(viewport);
        RefreshTabs();
    }

    private void RefreshTabs()
    {
        workspacePicker.Content = workspace + "  ▾";
        workspacePicker.ToolTip = "Switch workspace";
        tabStrip.Children.Clear();
        foreach (var tab in tabs.Where(t => t.Data.Workspace == workspace))
        {
            var row = new DockPanel { Margin = new Thickness(2), LastChildFill = true };
            if (!preferences.VerticalTabs) row.Width = tab.Data.Pinned ? 126 : 175;
            var close = MakeButton("×", () => CloseTab(tab), "Close " + tab.Data.Title);
            close.MinWidth = 27;
            close.Padding = new Thickness(4);
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
            var label = new TextBlock
            {
                Text = (tab.Data.Pinned ? "◆ " : "") + (IsProtected(tab) ? "◈ " : "") + tab.Data.Title,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var button = MakeButton("", () => SelectTab(tab), tab.Data.Title + " · " + Describe(tab));
            button.Content = label;
            if (tab == active || tab == comparison) button.SetResourceReference(Button.BorderBrushProperty, "Accent");
            row.ContextMenu = TabMenu(tab);
            row.PreviewMouseRightButtonDown += (_, _) => row.ContextMenu = TabMenu(tab);
            button.PreviewMouseLeftButtonDown += (_, e) => { dragging = tab; dragOrigin = e.GetPosition(tabStrip); };
            button.PreviewMouseMove += (_, e) =>
            {
                if (dragging != tab || e.LeftButton != MouseButtonState.Pressed ||
                    (e.GetPosition(tabStrip) - dragOrigin).Length < 10) return;
                dragging = null;
                DragDrop.DoDragDrop(button, new DataObject(typeof(BrowserTab), tab), DragDropEffects.Move);
            };
            row.AllowDrop = true;
            row.Drop += (_, e) =>
            {
                if (e.Data.GetData(typeof(BrowserTab)) is BrowserTab source && source != tab && tabs.Contains(source))
                {
                    tabs.Remove(source);
                    tabs.Insert(tabs.IndexOf(tab), source);
                    RefreshTabs();
                    Changed();
                }
            };
            row.Children.Add(button);
            tabStrip.Children.Add(row);
        }
    }

    private BrowserTab NewTab(string url = "", bool foreground = true)
    {
        var tab = new BrowserTab(new TabRecord { Workspace = workspace, Url = url, Title = url.Length == 0 ? "Speed Dial" : url });
        tabs.Add(tab);
        if (foreground) SelectTab(tab);
        else RefreshTabs();
        Changed();
        return tab;
    }

    private void SelectTab(BrowserTab tab)
    {
        if (!tabs.Contains(tab)) return;
        if (tab.Data.Workspace != workspace)
        {
            workspace = tab.Data.Workspace;
            comparison = null;
        }
        if (tab == comparison) comparison = active;
        if (tab != active && active is not null) active.LastActive = DateTime.UtcNow;
        active = focused = tab;
        tab.HeldUnloaded = false;
        tab.Failed = false;
        tab.LastActive = DateTime.UtcNow;
        UpdateHost();
        RefreshTabs();
        _ = EnsureView(tab);
        Changed();
    }

    private void SwitchWorkspace(string name)
    {
        if (workspace == name) return;
        workspace = name;
        comparison = null;
        var tab = tabs.Where(t => t.Data.Workspace == name).MaxBy(t => t.LastActive);
        if (tab is null) NewTab();
        else SelectTab(tab);
    }

    private readonly Stack<TabRecord> closedTabs = new();

    private void CloseTab(BrowserTab tab)
    {
        if (tab.Downloads > 0 && MessageBox.Show(this, "Closing this tab can interrupt its download. Close it?",
                Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        int index = tabs.IndexOf(tab);
        closedTabs.Push(tab.Data);
        tabs.Remove(tab);
        DisposeView(tab);
        if (tab == comparison) comparison = null;
        if (tab == active)
        {
            active = null;
            var next = tabs.Where(t => t.Data.Workspace == workspace).MinBy(t => Math.Abs(tabs.IndexOf(t) - index));
            if (next is null) NewTab();
            else SelectTab(next);
        }
        else
        {
            if (tab == focused) focused = active;
            UpdateHost();
            RefreshTabs();
        }
        Changed();
    }

    private void ReopenTab()
    {
        if (!closedTabs.TryPop(out var record)) return;
        var tab = new BrowserTab(record);
        tabs.Add(tab);
        SelectTab(tab);
    }

    private void UpdateHost()
    {
        foreach (var overlay in viewport.Children.Cast<UIElement>().Where(child => child is not WebView2).ToArray())
            viewport.Children.Remove(overlay);
        foreach (var view in viewport.Children.OfType<WebView2>())
            view.Visibility = Visibility.Hidden;
        viewport.ColumnDefinitions.Clear();
        viewport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(comparison is null ? 1 : splitRatio, GridUnitType.Star) });
        if (comparison is not null)
        {
            viewport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            viewport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - splitRatio, GridUnitType.Star) });
            var splitter = new GridSplitter { Width = 6, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = ColorBrush("#48445D") };
            splitter.DragCompleted += (_, _) =>
            {
                double width = viewport.ActualWidth - 6;
                if (width > 0) splitRatio = Math.Clamp(viewport.ColumnDefinitions[0].ActualWidth / width, .2, .8);
            };
            Grid.SetColumn(splitter, 1);
            viewport.Children.Add(splitter);
        }
        Mount(active, 0);
        Mount(comparison, 2);
        SyncAddress();
    }

    private void Mount(BrowserTab? tab, int column)
    {
        if (tab is null) return;
        FrameworkElement pane;
        if (tab.View is not null && tab.State != ViewState.Restoring)
        {
            Grid.SetColumn(tab.View, column);
            tab.View.Visibility = Visibility.Visible;
            tab.View.Margin = new Thickness(comparison is null ? 0 : 2);
            pane = new Border { IsHitTestVisible = false };
        }
        else if (tab.Data.Url.Length == 0) pane = SpeedDial();
        else
        {
            var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            center.Children.Add(new TextBlock { Text = tab.Failed ? "This page could not be loaded" : tab.HeldUnloaded ? "This tab is unloaded" : "Opening page…", FontSize = 19, Margin = new Thickness(4, 0, 4, 10) });
            if (tab.Failed || tab.HeldUnloaded) center.Children.Add(MakeButton("Reload tab", () =>
            {
                tab.Failed = tab.HeldUnloaded = false;
                _ = EnsureView(tab);
            }));
            pane = center;
        }
        var border = new Border { Child = pane, BorderThickness = comparison is null ? new Thickness(0) : new Thickness(2),
            IsHitTestVisible = tab.View is null || tab.State == ViewState.Restoring };
        border.SetResourceReference(Border.BorderBrushProperty, tab == focused ? "Accent" : "Control");
        border.Tag = tab;
        border.PreviewMouseDown += (_, _) => FocusTab(tab);
        Grid.SetColumn(border, column);
        viewport.Children.Add(border);
    }

    private void FocusTab(BrowserTab tab)
    {
        if (!IsForeground(tab) || focused == tab) return;
        focused = tab;
        foreach (var border in viewport.Children.OfType<Border>())
            border.SetResourceReference(Border.BorderBrushProperty, border.Tag == focused ? "Accent" : "Control");
        SyncAddress();
    }

    private void SyncAddress()
    {
        updating = true;
        address.Text = focused?.Data.Url ?? "";
        updating = false;
        var core = CurrentCore();
        back.IsEnabled = core?.CanGoBack == true;
        forward.IsEnabled = core?.CanGoForward == true;
        if (focused is not null) status.Text = Describe(focused);
    }

    private CoreWebView2? CurrentCore() => focused?.View?.CoreWebView2;
    private bool IsForeground(BrowserTab tab) => tab == active || tab == comparison;
    private void Navigate(string input)
    {
        var target = focused ?? active;
        if (target is null) return;
        string? url = Resolve(input);
        if (url is null)
        {
            status.Text = "Enter a web address or search term.";
            return;
        }
        NavigateTab(target, url);
    }

    private string? Resolve(string input)
    {
        input = input.Trim();
        if (input.Length == 0) return "";
        if (Uri.TryCreate(input, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            return uri.AbsoluteUri;
        if (input.Contains("://")) return null;
        if (!input.Any(char.IsWhiteSpace) && (input.Contains('.') || input.StartsWith("localhost", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate("https://" + input, UriKind.Absolute, out uri)) return uri.AbsoluteUri;
        if (input.StartsWith("g ", StringComparison.OrdinalIgnoreCase))
            return "https://www.google.com/search?q=" + Uri.EscapeDataString(input[2..]);
        if (input.StartsWith("ddg ", StringComparison.OrdinalIgnoreCase))
            return "https://duckduckgo.com/?q=" + Uri.EscapeDataString(input[4..]);
        var search = preferences.SearchUrl.Replace("{query}", Uri.EscapeDataString(input), StringComparison.Ordinal);
        return Uri.TryCreate(search, UriKind.Absolute, out uri) && uri.Scheme is "https" or "http" ? search : null;
    }

    private void NavigateTab(BrowserTab tab, string url)
    {
        tab.Data.Url = url;
        tab.Data.Scroll = 0;
        tab.HeldUnloaded = tab.Failed = false;
        if (url.Length == 0)
        {
            tab.Data.Title = "Speed Dial";
            DisposeView(tab);
        }
        else if (tab.View?.CoreWebView2 is { } core)
        {
            core.Resume();
            tab.State = ViewState.Live;
            core.Navigate(url);
        }
        else _ = EnsureView(tab);
        UpdateHost();
        RefreshTabs();
        Changed();
    }

    private void AddressKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && suggestions.IsOpen)
        {
            suggestionList.SelectedIndex = Math.Min(suggestionList.SelectedIndex + 1, suggestionList.Items.Count - 1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && suggestions.IsOpen)
        {
            suggestionList.SelectedIndex = Math.Max(-1, suggestionList.SelectedIndex - 1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (suggestions.IsOpen && suggestionList.SelectedItem is Link) AcceptSuggestion();
            else { suggestions.IsOpen = false; Navigate(address.Text); }
            focused?.View?.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape) { suggestions.IsOpen = false; SyncAddress(); }
    }

    private void UpdateSuggestions()
    {
        string query = address.Text.Trim();
        var links = isPrivate || query.Length < 2 || !address.IsKeyboardFocusWithin ? []
            : library.Bookmarks.Concat(library.History).Where(link => Matches(query, link.Title, link.Url)).DistinctBy(l => l.Url).Take(8).ToArray();
        suggestionList.ItemsSource = links;
        suggestions.Width = address.ActualWidth;
        suggestions.IsOpen = links.Length > 0;
    }

    private void AcceptSuggestion()
    {
        if (suggestionList.SelectedItem is not Link link) return;
        suggestions.IsOpen = false;
        Navigate(link.Url);
    }

    private void Changed()
    {
        if (isPrivate || closing) return;
        autosave.Stop();
        autosave.Start();
    }

    private async Task Save()
    {
        if (isPrivate) return;
        await writes.WaitAsync();
        try
        {
            var session = new SessionData
            {
                Workspace = workspace, Selected = active is null ? 0 : tabs.IndexOf(active),
                Tabs = tabs.Select(t => t.Data).ToList(), Workspaces = workspaces
            };
            string sessionJson = JsonSerializer.Serialize(session, BrowserStore.Json);
            string libraryJson = JsonSerializer.Serialize(library, BrowserStore.Json);
            string settingsJson = JsonSerializer.Serialize(preferences, BrowserStore.Json);
            await BrowserStore.Write("session.json", sessionJson);
            await BrowserStore.Write("library.json", libraryJson);
            await BrowserStore.Write("settings.json", settingsJson);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = "Luxi could not save browser data. " + ex.Message;
        }
        finally { writes.Release(); }
    }

    private async Task CleanPrivateProfile()
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            try
            {
                if (Directory.Exists(profilePath)) Directory.Delete(profilePath, true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { await Task.Delay(350); }
        }
    }
}
