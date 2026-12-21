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
    private readonly DockPanel chrome = new() { LastChildFill = true, Margin = new Thickness(10, 0, 10, 7) };
    private readonly Border tabBand = new();
    private readonly Border header = new() { Margin = new Thickness(10, 7, 10, 9) };
    private readonly Border viewportFrame = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly DockPanel browserBody = new();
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
    private static readonly SemaphoreSlim writes = new(1);
    private static readonly Lazy<LibraryData> ordinaryLibrary = new(() => BrowserStore.Read<LibraryData>("library.json"));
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
        library = isPrivate ? new() : ordinaryLibrary.Value;
        var session = isPrivate || !preferences.RestoreSession ? new SessionData() : BrowserStore.Read<SessionData>("session.json");
        workspaces = session.Workspaces.Count == 0 ? ["Main"] : session.Workspaces;
        workspace = workspaces.Contains(session.Workspace) ? session.Workspace : workspaces[0];
        tabs.AddRange(session.Tabs.Select(record => new BrowserTab(record)));
        profilePath = isPrivate ? Path.Combine(BrowserStore.Root, "Private", Guid.NewGuid().ToString("N"))
            : Path.Combine(BrowserStore.Root, "WebView2");

        Title = isPrivate ? "Luxi Browser · Private" : "Luxi Browser";
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Luxi.ico"));
        Width = 1240;
        Height = 800;
        MinWidth = 560;
        MinHeight = 400;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "Surface");
        StyleCaption(this);
        Content = shell;
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var headerRows = new StackPanel();
        headerRows.Children.Add(tabBand);
        headerRows.Children.Add(chrome);
        header.Child = headerRows;
        StyleGlass(header);
        shell.Children.Add(header);
        Grid.SetRow(browserBody, 1);
        shell.Children.Add(browserBody);
        var rail = CreateRail();
        DockPanel.SetDock(rail, Dock.Left);
        browserBody.Children.Add(rail);
        var viewportStack = new DockPanel();
        viewportFrame.Child = viewportStack;
        StyleGlass(viewportFrame);
        browserBody.Children.Add(viewportFrame);
        status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        status.FontSize = 11;
        var footer = new Border { Child = status, BorderThickness = new Thickness(0, 1, 0, 0) };
        footer.SetResourceReference(Border.BorderBrushProperty, "Line");
        DockPanel.SetDock(footer, Dock.Bottom);
        viewportStack.Children.Add(footer);
        viewportStack.Children.Add(layout);

        back = AddChrome("\uE72B", "Back", () => CurrentCore()?.GoBack());
        forward = AddChrome("\uE72A", "Forward", () => CurrentCore()?.GoForward());
        AddChrome("\uE72C", "Reload", () => CurrentCore()?.Reload());
        AddChrome("\uE80F", "Home", () => Navigate(preferences.Homepage));
        var menuButton = AddChrome("\uE712", "Browser menu", () => { }, Dock.Right);
        menuButton.Click += (_, _) => ShowBrowserMenu(menuButton);
        AddChrome("\uE734", "Bookmark this page", Bookmark, Dock.Right);
        AddChrome("\uE8A7", "Split View", ShowSplitPicker, Dock.Right);
        AddChrome("\uE721", "Command palette · Ctrl+Shift+P", ShowPalette, Dock.Right);
        var addressPanel = SearchField(address, "Search or enter an address", "\uE721");
        addressPanel.Margin = new Thickness(7, 0, 5, 0);
        var addressShortcut = new TextBlock
        {
            Text = "Ctrl+L", FontFamily = new FontFamily("Consolas"), FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 13, 0), IsHitTestVisible = false
        };
        addressShortcut.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        address.Padding = new Thickness(34, 5, 57, 5);
        addressPanel.Children.Add(addressShortcut);
        System.Windows.Automation.AutomationProperties.SetName(address, "Address and search");
        address.TextChanged += (_, _) =>
        {
            if (updating || !address.IsKeyboardFocusWithin) return;
            suggestionsDelay.Stop();
            suggestionsDelay.Start();
        };
        address.GotKeyboardFocus += (_, _) => address.SelectAll();
        address.PreviewKeyDown += AddressKeyDown;
        chrome.Children.Add(addressPanel);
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
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) MoveNoticesToDesktop(); };
        Closing += async (_, e) =>
        {
            // The WPF wrapper synchronously calls Window.Close before our CoreWebView2
            // handler runs. Only the requesting popup may close, never the host.
            if (new System.Diagnostics.StackTrace().GetFrames().Any(frame =>
                frame.GetMethod() is { Name: "CoreWebView2_WindowCloseRequested" } method &&
                method.DeclaringType?.Assembly == typeof(Microsoft.Web.WebView2.Wpf.WebView2CompositionControl).Assembly))
            {
                e.Cancel = true;
                return;
            }
            if (canClose) return;
            e.Cancel = true;
            if (closing) return;
            if (TryCloseToTray()) return;
            closing = true;
            RemoveTray();
            siteAnswer?.TrySetResult(null);
            if (promptFrame is not null) promptFrame.Continue = false;
            scheduler.Stop();
            CloseDrawer();
            CloseExtensionPopup();
            CloseChromePanel();
            chromeUpdate.Stop();
            if (htmlChrome) StatusText.RemoveValueChanged(status, OnChromeStatusChanged);
            autosave.Stop();
            suggestionsDelay.Stop();
            await Save();
            foreach (var tab in tabs.ToArray()) DisposeView(tab);
            DisposeWarmPage();
            if (!isPrivate) await downloadWrite;
            chromeView?.Dispose();
            canClose = true;
            if (isPrivate) await Task.Run(CleanPrivateProfile);
            Close();
        };
        ApplyAppearance();
        Loaded += async (_, _) =>
        {
            if (htmlChrome) return;
            var chromeStartup = InitializeChrome();
            _ = WarmFirstPage();
            await chromeStartup;
            if (closing) return;
            var restored = tabs.ElementAtOrDefault(session.Selected);
            if (restored?.Data.Workspace != workspace) restored = tabs.FirstOrDefault(t => t.Data.Workspace == workspace);
            if (active is null)
            {
                if (restored is null) NewTab(preferences.Homepage);
                else SelectTab(restored);
            }
            if (preferences.RestoreProtected)
                foreach (var tab in tabs.Where(t => t != active && IsProtected(t))) _ = EnsureView(tab);
            scheduler.Start();
        };
    }

    public void OpenExternal(string url)
    {
        if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            var tab = NewTab(url, false);
            tab.LocalDocument = url;
            SelectTab(tab);
        }
        else NewTab(url);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private Button AddChrome(string label, string hint, Action action, Dock dock = Dock.Left)
    {
        var button = IconButton(label, hint, action);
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
        shell.SetResourceReference(Panel.BackgroundProperty, "Field");
        if (!SystemParameters.HighContrast) shell.Background = ColorBrush("#050507");
        if (frameBrush is not null)
        {
            frameBrush.Opacity = .28;
            shell.Background = new DrawingBrush(new DrawingGroup
            {
                Children =
                {
                    new GeometryDrawing((Brush)FindResource("Field"), null, new RectangleGeometry(new Rect(0, 0, 1, 1))),
                    new GeometryDrawing(frameBrush, null, new RectangleGeometry(new Rect(0, 0, 1, 1)))
                }
            });
        }
        RebuildLayout();
        UpdateHost();
        SendChromeAppearance();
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
        if (htmlChrome) { ScheduleChromeState(); return; }
        layout.Children.Clear();
        layout.ColumnDefinitions.Clear();
        layout.RowDefinitions.Clear();
        tabBand.Child = null;
        var tabsDock = new DockPanel { LastChildFill = true, Margin = new Thickness(10, 5, 10, 4) };
        if (workspacePicker.Parent is Panel parent) parent.Children.Remove(workspacePicker);
        if (tabScroll.Parent is Panel scrollParent) scrollParent.Children.Remove(tabScroll);
        var vertical = preferences.VerticalTabs;
        tabStrip.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        tabScroll.HorizontalScrollBarVisibility = vertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        tabScroll.VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        if (!vertical)
        {
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 9, 0) };
            var mark = MarkTile(28, 15, 10);
            mark.Margin = new Thickness(0, 0, 7, 0);
            brand.Children.Add(mark);
            brand.Children.Add(new TextBlock { Text = isPrivate ? "Luxi · Private" : "Luxi", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(brand, Dock.Left);
            tabsDock.Children.Add(brand);
        }
        DockPanel.SetDock(workspacePicker, vertical ? Dock.Top : Dock.Left);
        tabsDock.Children.Add(workspacePicker);
        var newTab = IconButton("\uE710", "New tab · Ctrl+T", () => NewTab());
        if (vertical)
        {
            newTab.Content = IconLabel("\uE710", "New tab", 13);
            newTab.HorizontalContentAlignment = HorizontalAlignment.Left;
        }
        DockPanel.SetDock(newTab, vertical ? Dock.Top : Dock.Right);
        tabsDock.Children.Add(newTab);
        tabsDock.Children.Add(tabScroll);
        tabsDock.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
        browserBody.Children[0].Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
        viewportFrame.Margin = fullscreen ? new Thickness(0) : new Thickness(0, 0, 10, 10);
        viewportFrame.BorderThickness = fullscreen ? new Thickness(0) : new Thickness(1);
        viewport.SetResourceReference(Panel.BackgroundProperty, "Field");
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
            layout.Children.Add(tabsDock);
        }
        else
        {
            tabBand.Child = tabsDock;
        }
        layout.Children.Add(viewport);
        RefreshTabs();
    }

    private void RefreshTabs()
    {
        if (htmlChrome) { ScheduleChromeState(); return; }
        workspacePicker.Content = IconLabel("\uE81E", workspace + "  ▾", 13);
        workspacePicker.MaxWidth = preferences.VerticalTabs ? double.PositiveInfinity : 150;
        workspacePicker.ToolTip = "Switch workspace";
        tabStrip.Children.Clear();
        foreach (var tab in tabs.Where(t => t.Data.Workspace == workspace))
        {
            var row = new DockPanel { Margin = new Thickness(2), LastChildFill = true };
            var surface = new Border { Child = row, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Margin = new Thickness(3, 1, 3, 1) };
            if (!preferences.VerticalTabs) surface.Width = tab.Data.Pinned ? 126 : 189;
            bool visible = tab == active || tab == comparison;
            surface.SetResourceReference(Border.BackgroundProperty, visible ? "Selected" : "Control");
            surface.SetResourceReference(Border.BorderBrushProperty, visible ? "Accent" : "Line");
            var close = IconButton("\uE711", "Close " + tab.Data.Title, () => CloseTab(tab));
            close.MinWidth = 27;
            close.MinHeight = 26;
            close.Margin = new Thickness(0);
            close.Padding = new Thickness(3);
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
            var tabOptions = IconButton("\uE712", "Tab options for " + tab.Data.Title, () =>
            {
                var menu = TabMenu(tab);
                menu.PlacementTarget = row;
                menu.Placement = PlacementMode.Bottom;
                menu.IsOpen = true;
            });
            tabOptions.MinWidth = tabOptions.MinHeight = 23;
            tabOptions.Margin = new Thickness(0);
            tabOptions.Padding = new Thickness(2);
            DockPanel.SetDock(tabOptions, Dock.Right);
            row.Children.Add(tabOptions);
            var label = IconLabel(tab.Data.Pinned ? "\uE718" : tab.Data.Url.Length == 0 ? "\uE8A5" : "\uE774", tab.Data.Title, 12);
            if (IsProtected(tab))
            {
                var indicator = Glyph("\uE72E", 11);
                indicator.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                indicator.Margin = new Thickness(4, 0, 0, 0);
                DockPanel.SetDock(indicator, Dock.Right);
                label.Children.Insert(1, indicator);
            }
            var button = MakeButton("", () => SelectTab(tab), tab.Data.Title + " · " + Describe(tab));
            button.Content = label;
            button.Background = Brushes.Transparent;
            button.Padding = new Thickness(6, 3, 2, 3);
            button.Margin = new Thickness(0);
            button.MinHeight = 26;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            row.ContextMenu = TabMenu(tab);
            row.PreviewMouseRightButtonDown += (_, _) => row.ContextMenu = TabMenu(tab);
            row.PreviewMouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                e.Handled = true;
                CloseTab(tab);
            };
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
            tabStrip.Children.Add(surface);
        }
    }

    private BrowserTab NewTab(string url = "", bool foreground = true)
    {
        var tab = new BrowserTab(new TabRecord { Workspace = workspace, Url = url, Title = InternalPageTitle(url) ?? url })
        {
            RecordNextNavigation = true
        };
        tabs.Add(tab);
        if (foreground) SelectTab(tab);
        else RefreshTabs();
        Changed();
        return tab;
    }

    private void SelectTab(BrowserTab tab)
    {
        if (!tabs.Contains(tab)) return;
        if (active != tab) CacheTabPreview(active);
        if (requestingTab != null && requestingTab != tab) CancelSitePrompt(requestingTab);
        CloseExtensionPopup();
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
        if (tab.Data.Url.Length == 0) FocusSpeedDial();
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

    private void CloseTab(BrowserTab tab) => CloseTabInternal(tab, true);

    private void CloseTabInternal(BrowserTab tab, bool remember)
    {
        if (!tabs.Contains(tab)) return;
        if (tab.Downloads > 0 && PromptInChrome("Close tab?", "Closing this tab can interrupt its download.", confirmOnly: true, submitLabel: "Close tab") == null) return;
        int index = tabs.IndexOf(tab);
        if (remember && tab.Data.Url != AccountUrl) closedTabs.Push(tab.Data);
        tabs.Remove(tab);
        ForgetTabPreview(tab);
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
        foreach (var overlay in viewport.Children.Cast<UIElement>().Where(child => child is not WebView2CompositionControl).ToArray())
            viewport.Children.Remove(overlay);
        foreach (var view in viewport.Children.OfType<WebView2CompositionControl>())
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
                ScheduleChromeState();
            };
            Grid.SetColumn(splitter, 1);
            viewport.Children.Add(splitter);
        }
        Mount(active, 0);
        Mount(comparison, 2);
        SyncAddress();
        ApplyChromeLayout();
    }

    private void Mount(BrowserTab? tab, int column)
    {
        if (tab is null) return;
        if (tab.AccountView is { } account)
        {
            Grid.SetColumn(account, column);
            account.Visibility = Visibility.Visible;
            return;
        }
        if (htmlChrome && InternalPageTitle(tab.Data.Url) is not null) return;
        if (htmlChrome && comparison is null && (tab.View is null || tab.State == ViewState.Restoring)) return;
        FrameworkElement pane;
        if (tab.View is not null && tab.State != ViewState.Restoring)
        {
            Grid.SetColumn(tab.View, column);
            tab.View.Visibility = Visibility.Visible;
            tab.View.Margin = new Thickness(comparison is null ? 0 : 2);
            pane = new Border { IsHitTestVisible = false };
        }
        else if (tab.Data.Url.Length == 0) pane = SpeedDial();
        else if (IsDownloadsTab(tab)) pane = MakeButton("Show download history", ShowDownloads);
        else if (IsStoreTab(tab))
        {
            var store = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            store.Children.Add(new TextBlock { Text = "Extensions Store", FontSize = 20 });
            store.Children.Add(MakeButton("Browse Chrome Web Store", BrowseChromeWebStore));
            if (!isPrivate)
            {
                store.Children.Add(MakeButton("Add extension", ImportStoreExtension));
                store.Children.Add(MakeButton("Manage extensions", ShowExtensions));
            }
            pane = store;
        }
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
        if (findOwner != null && focused != findOwner) CloseFind();
        updating = true;
        address.Text = focused?.Data.Url ?? "";
        updating = false;
        var core = CurrentCore();
        back.IsEnabled = core?.CanGoBack == true;
        forward.IsEnabled = core?.CanGoForward == true;
        if (focused is not null) status.Text = Describe(focused);
        ScheduleChromeState();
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
        if (input.Equals("luxi://speed-dial", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("luxi://speed-dial/", StringComparison.OrdinalIgnoreCase)) return "";
        if (!isPrivate && input.TrimEnd('/').Equals(AccountUrl, StringComparison.OrdinalIgnoreCase)) return AccountUrl;
        if (input.Equals(ExtensionStoreUrl, StringComparison.OrdinalIgnoreCase) ||
            input.Equals(ExtensionStoreUrl + "/", StringComparison.OrdinalIgnoreCase)) return ExtensionStoreUrl;
        if (input.Equals(DownloadsUrl, StringComparison.OrdinalIgnoreCase) ||
            input.Equals(DownloadsUrl + "/", StringComparison.OrdinalIgnoreCase)) return DownloadsUrl;
        if (Uri.TryCreate(input, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            return uri.AbsoluteUri;
        foreach (var shortcut in SearchShortcuts)
            if (input.StartsWith(shortcut.Key + " ", StringComparison.OrdinalIgnoreCase))
                return shortcut.Prefix + Uri.EscapeDataString(input[(shortcut.Key.Length + 1)..].TrimStart());
        if (input.Contains("://")) return null;
        if (!input.Any(char.IsWhiteSpace) && (input.Contains('.') || input.StartsWith("localhost", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate("https://" + input, UriKind.Absolute, out uri)) return uri.AbsoluteUri;
        var search = preferences.SearchUrl.Replace("{query}", Uri.EscapeDataString(input), StringComparison.Ordinal);
        return Uri.TryCreate(search, UriKind.Absolute, out uri) && uri.Scheme is "https" or "http" ? search : null;
    }

    private void NavigateTab(BrowserTab tab, string url)
    {
        if (tab.AccountView != null) DisposeView(tab);
        tab.Data.Url = url;
        tab.Data.Scroll = 0;
        tab.HeldUnloaded = tab.Failed = false;
        if (InternalPageTitle(url) is { } title)
        {
            ForgetTabPreview(tab);
            tab.Data.Title = title;
            DisposeView(tab);
            if (url == AccountUrl) _ = EnsureAccount(tab);
        }
        else if (tab.View?.CoreWebView2 is { } core)
        {
            core.Resume();
            tab.State = ViewState.Live;
            core.Navigate(url);
        }
        else
        {
            tab.RecordNextNavigation = true;
            _ = EnsureView(tab);
        }
        UpdateHost();
        RefreshTabs();
        if (tab == focused && url.Length == 0) FocusSpeedDial();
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
                Workspace = workspace, Selected = active is null ? 0 : tabs.TakeWhile(t => t != active).Count(t => t.LocalDocument == null),
                Tabs = tabs.Where(t => t.LocalDocument == null).Select(t => t.Data).ToList(), Workspaces = workspaces
            };
            string sessionJson = JsonSerializer.Serialize(session, BrowserStore.Json);
            PruneSavedTags();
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
