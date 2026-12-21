using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Luxi;

public partial class BrowserWindow
{
    private const string ChromeHost = "luxi-ui.invalid";
    private const string ChromeAddress = "https://" + ChromeHost + "/index.html";
    private readonly DispatcherTimer chromeUpdate = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private WebView2CompositionControl? chromeView;
    private static Task<CoreWebView2Environment>? ordinaryChromeEnvironment;
    private bool chromeReady;
    private bool htmlChrome;
    private Interaction? chromePanel;
    private Action? chromePanelClosed;
    private int chromeGeneration;
    private int chromeMenuGeneration;
    private readonly List<Action> chromeMenuActions = [];
    private Rect chromeBounds;
    private List<Rect> chromeCuts = [];
    private bool chromeCovered;
    private long lastChromePointer;
    private DispatcherFrame? promptFrame;
    private string? promptAnswer;
    private int promptSequence;
    private static readonly DependencyPropertyDescriptor StatusText = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    private sealed record Interaction(int Generation, string Title, IReadOnlyList<ActionRow> Rows, string? Help, bool Palette, bool Live, string? Empty, string? Metrics);

    private static readonly (string Site, Link Link)[] DefaultDial =
    [
        ("wikipedia", new("Wikipedia", "https://www.wikipedia.org/")),
        ("learn", new("Microsoft Learn", "https://learn.microsoft.com/")),
        ("github", new("GitHub", "https://github.com/")),
        ("osm", new("OpenStreetMap", "https://www.openstreetmap.org/"))
    ];

    private Task<CoreWebView2Environment> GetEnvironment() => environment ??= isPrivate
        ? CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(profilePath, "Pages"),
            options: new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = NetworkArguments })
        : ordinaryEnvironment ??= CoreWebView2Environment.CreateAsync(userDataFolder: profilePath,
            options: new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true, AdditionalBrowserArguments = NetworkArguments });

    private static string NetworkArguments => CurrentRoute.Length == 0 ? "" : "--proxy-server=" + CurrentRoute + " --force-webrtc-ip-handling-policy=disable_non_proxied_udp";

    private Task<CoreWebView2Environment> GetChromeEnvironment() => isPrivate
        ? CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(profilePath, "Shell"))
        : ordinaryChromeEnvironment ??= CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(BrowserStore.Root, "Shell"));

    private async Task InitializeChrome()
    {
        var wrapper = new Grid();
        wrapper.Background = ColorBrush("#050507");
        var surface = new WebView2CompositionControl { DefaultBackgroundColor = System.Drawing.Color.FromArgb(5, 5, 7) };
        chromeView = surface;
        wrapper.Children.Add(surface);
        var pages = new Canvas { ClipToBounds = true };
        wrapper.Children.Add(pages);
        extensionLayer = new Canvas { ClipToBounds = true };
        wrapper.Children.Add(extensionLayer);
        extensionLayer.SizeChanged += (_, _) => PositionExtensionPopup();
        wrapper.PreviewMouseDown += (_, _) =>
        {
            if (extensionPopup is { IsMouseOver: false }) CloseExtensionPopup();
        };
        layout.Children.Remove(viewport);
        viewport.Background = null;
        pages.Children.Add(viewport);
        viewport.MouseMove += (_, e) =>
        {
            long now = Environment.TickCount64;
            if (now - lastChromePointer < 32 || SystemParameters.ClientAreaAnimation == false) return;
            lastChromePointer = now;
            var at = e.GetPosition(wrapper);
            SendChrome(new { type = "pointer", x = at.X, y = at.Y });
        };
        viewport.PreviewMouseDown += (_, _) => SendChrome(new { type = "dismiss-menus" });
        Content = wrapper;
        htmlChrome = true;
        WindowStyle = WindowStyle.None;
        WindowChromeSetup();
        chromeUpdate.Tick += (_, _) => { chromeUpdate.Stop(); SendChromeState(); };
        StatusText.AddValueChanged(status, OnChromeStatusChanged);

        try
        {
            var shared = await GetChromeEnvironment();
            if (closing) return;
            knownEnvironments.Add(shared);
            var options = shared.CreateCoreWebView2ControllerOptions();
            options.ProfileName = "LuxiChrome";
            options.IsInPrivateModeEnabled = isPrivate;
            await surface.EnsureCoreWebView2Async(shared, options);
            if (closing) return;
            var core = surface.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.NavigationStarting += (_, e) => e.Cancel = e.Uri != ChromeAddress;
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; };
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.WebMessageReceived += ReceiveChrome;
            core.SetVirtualHostNameToFolderMapping(ChromeHost,
                Path.Combine(AppContext.BaseDirectory, "Assets", "Chrome"), CoreWebView2HostResourceAccessKind.Deny);
            core.Navigate(ChromeAddress);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Runtime.InteropServices.COMException or WebView2RuntimeNotFoundException)
        {
            if (closing) return;
            wrapper.Children.Clear();
            wrapper.Children.Add(new TextBlock
            {
                Text = "Luxi could not open its interface. " + ex.Message,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28), VerticalAlignment = VerticalAlignment.Center
            });
        }
    }

    private void WindowChromeSetup()
    {
        var frame = new System.Windows.Shell.WindowChrome
        {
            CaptionHeight = 0, GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = SystemParameters.WindowResizeBorderThickness,
            UseAeroCaptionButtons = false
        };
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, frame);
    }

    private void OnChromeStatusChanged(object? sender, EventArgs args) => ScheduleChromeState();

    private void FocusChromeAddress()
    {
        if (!htmlChrome) { address.Focus(); address.SelectAll(); return; }
        if (chromePanel?.Palette == true) CloseChromePanel();
        chromeView?.Focus();
        SendChrome(new { type = "focus-address" });
    }

    private void FocusSpeedDial()
    {
        if (fullscreen && fullscreenFromPage) ToggleFullscreen();
        if (!htmlChrome) { FocusChromeAddress(); return; }
        if (!chromeReady || closing || promptFrame is not null) return;
        if (chromePanel?.Palette == true) CloseChromePanel();
        chromeView?.Focus();
        // Render the new tab before focusing it. Never refocus on timer-driven updates.
        chromeUpdate.Stop();
        SendChromeState(focusDial: true);
    }

    private void ScheduleChromeState()
    {
        if (chromeReady && !closing && !chromeUpdate.IsEnabled) chromeUpdate.Start();
    }

    private void SendChrome(object message)
    {
        if (!chromeReady || closing || chromeView?.CoreWebView2 is not { } core) return;
        core.PostWebMessageAsJson(JsonSerializer.Serialize(message));
    }

    private void SendChromeState(bool focusDial = false)
    {
        if (!chromeReady) return;
        var core = CurrentCore();
        var dial = library.Bookmarks.Count == 0
            ? DefaultDial.Select(item => new { site = (string?)item.Site, title = item.Link.Title, url = item.Link.Url, editable = false, index = -1 })
            : library.Bookmarks.Take(48).Select((link, index) => new
            {
                site = (string?)DefaultDial.FirstOrDefault(item => item.Link.Url == link.Url).Site,
                title = link.Title, url = link.Url, editable = true, index
            });
        var url = focused?.Data.Url ?? "";
        var dialTab = focused?.Data.Url.Length == 0 ? focused :
            active?.Data.Url.Length == 0 ? active : comparison?.Data.Url.Length == 0 ? comparison : null;
        var data = new
        {
            home = HomeAppearance(), isWebPage = core is not null, loading = focused?.Loading == true,
            focusDial, dialId = dialTab?.InstanceId, focusedId = focused?.InstanceId,
            openDials = tabs.Where(tab => tab.Data.Url.Length == 0).Select(tab => tab.InstanceId),
            workspace, workspaces = workspaces.Select((name, index) => new { name, index, count = tabs.Count(t => t.Data.Workspace == name) }),
            tabs = tabs.Select((tab, index) => new
            {
                id = index, instanceId = tab.InstanceId, title = tab.Data.Title, url = tab.Data.Url, description = Describe(tab),
                pinned = tab.Data.Pinned, keep = IsProtected(tab), active = tab == active || tab == comparison,
                group = tab.Data.Group,
                loading = tab.Loading, muted = tab.Data.Muted, playing = tab.Playing,
                tab.Data.Workspace
            }).Where(t => t.Workspace == workspace),
            dial = isPrivate ? dial.Take(0) : dial,
            address = url, privateWindow = isPrivate, fullscreen,
            speedDial = active is null || active.Data.Url.Length == 0 || comparison?.Data.Url.Length == 0,
            dialPane = comparison is null ? "" : dialTab == active ? "left" : "right",
            extensionStore = IsStoreVisible,
            storePane = comparison is null ? "" : IsStoreTab(active) ? "left" : "right",
            storeImportStatus, storeImportBusy,
            downloadsPage = DownloadsVisible,
            downloadsPane = comparison is null ? "" : IsDownloadsTab(active) ? "left" : "right",
            splitRatio,
            failed = comparison is null && (active?.Failed == true || active?.HeldUnloaded == true),
            status = status.Text ?? "", google = preferences.SearchUrl == Preferences.GoogleSearch,
            zoom = (int)Math.Round((focused?.Data.Zoom ?? 1) * 100),
            bookmarked = url.Length != 0 && library.Bookmarks.Any(link => link.Url == url),
            back = core?.CanGoBack == true, forward = core?.CanGoForward == true,
            columns = Math.Clamp(preferences.DialColumns, 2, 8), vertical = preferences.VerticalTabs,
            right = preferences.SidebarRight, sidebar = Math.Clamp(preferences.SidebarWidth, 145, 350)
        };
        SendChrome(new { type = "state", data });
        RefreshAtlas();
        RefreshSwitcher();
    }

    private void SendChromeAppearance()
    {
        if (!chromeReady) return;
        static string? Encode(ImageBrush? image)
        {
            if (image?.ImageSource is not BitmapSource bitmap) return null;
            var encoder = new JpegBitmapEncoder { QualityLevel = 85 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return "data:image/jpeg;base64," + Convert.ToBase64String(stream.ToArray());
        }
        SendChrome(new { type = "appearance", dial = Encode(dialBrush), frame = Encode(frameBrush), fit = preferences.WallpaperFit });
    }

    private void ReceiveChrome(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != ChromeAddress || closing) return;
        string payload = e.WebMessageAsJson;
        Dispatcher.BeginInvoke(() => HandleChromeMessage(payload));
    }

    private void HandleChromeMessage(string payload)
    {
        if (closing) return;
        try
        {
            using var document = JsonDocument.Parse(payload);
            var message = document.RootElement;
            if (message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("action", out var command) ||
                command.ValueKind != JsonValueKind.String || !message.TryGetProperty("value", out var value)) return;
            if (HandleLibraryPlusCommand(command.GetString(), value)) return;
            if (HandleCleanupCommand(command.GetString(), value)) return;
            if (HandleSwitcherCommand(command.GetString(), value)) return;
            if (HandleAtlasCommand(command.GetString(), value) || HandleCaptureCommand(command.GetString(), value)) return;
            switch (command.GetString())
            {
                case "tool-view": CloseChromePanel(notify: false); return;
                case "home-setting": EditHomeAppearance(value); return;
                case "theme":
                    lightTheme = value.GetBoolean();
                    foreach (var t in tabs)
                        t.AccountView?.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "theme", light = lightTheme }));
                    return;
                case "ready":
                    chromeReady = true;
                    SendChromeAppearance();
                    if (focused?.Data.Url.Length == 0) FocusSpeedDial();
                    else SendChromeState();
                    ShowUpdateReceipt();
                    OfferAccount();
                    return;
                case "whats-new": ShowUpdateReceipt(manual: true); return;
                case "receipt-close": receiptOpen = false; OfferAccount(); return;
                case "layout": SetChromeLayout(value); return;
                case "suggest": SuggestChrome(value); return;
                case "tab-menu": ShowChromeTabMenu(value); return;
                case "dial-menu": ShowChromeDialMenu(value); return;
                case "run-menu": RunChromeMenu(value); break;
                case "run-row": RunChromeRow(value); break;
                case "close-panel": CloseChromePanel(); break;
                case "prompt-result": FinishChromePrompt(value); break;
                case "notice-click":
                    if (value.GetInt32() == -1) AcceptLoginOffer();
                    else EndNotice(value.GetInt32(), true);
                    break;
                case "notice-dismiss": EndNotice(value.GetInt32()); break;
                case "switch-tab": if (FindChromeTab(value) is { } select) SelectTab(select); break;
                case "close-tab": if (FindChromeTab(value) is { } close) CloseTab(close); break;
                case "move-tab": MoveChromeTab(value); break;
                case "workspace":
                    if (value.TryGetInt32(out int workspaceIndex) && workspaceIndex >= 0 && workspaceIndex < workspaces.Count)
                        SwitchWorkspace(workspaces[workspaceIndex]);
                    break;
                case "new-workspace": AddWorkspace(); break;
                case "panel": OpenChromePanel(value.GetString()); break;
                case "extensions-store": OpenExtensionStore(); break;
                case "toolbar-extensions": SendToolbarExtensions(); break;
                case "extension-manage": ShowExtensions(); break;
                case "toolbar-extension-open":
                    if (value.ValueKind == JsonValueKind.String && value.GetString() is { Length: 32 } extensionId)
                        OpenToolbarExtension(extensionId);
                    break;
                case "store-details":
                    if (!isPrivate && IsStoreVisible && value.GetString() is { Length: 32 } itemId && ChromeStorePackage.ParseListing(itemId) == itemId)
                        OpenStoreExtensionDetails(itemId);
                    break;
                case "store-discover":
                    if (IsStoreVisible && value.GetString() is { Length: 32 } featured && ChromeStorePackage.ParseListing(featured) == featured)
                        NewTab("https://chromewebstore.google.com/detail/" + featured);
                    break;
                case "network": if(!isPrivate) NetworkPanel(); return;
                case "store-browse": if (IsStoreVisible) BrowseChromeWebStore(); break;
                case "store-import": if (IsStoreVisible) ImportStoreExtension(); break;
                case "downloads-refresh": SendDownloads(); break;
                case "downloads-action": if (DownloadsVisible) DownloadAction(value); break;
                case "downloads-clear": if (DownloadsVisible) ClearDownloadHistory(); break;
                case "downloads-cancel":
                    if (DownloadsVisible && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out Guid download))
                        CancelDownload(download);
                    break;
                case "store-manage": if (IsStoreVisible) ShowExtensions(); break;
                case "navigate": if (value.GetString() is { Length: <= 8192 } input) Navigate(input); break;
                case "open-input":
                    if (value.GetString() is { Length: > 0 and <= 8192 } text && Resolve(text) is { } target)
                        NewTab(target);
                    break;
                case "dial-background":
                    if (!isPrivate && value.GetString() is { } link &&
                        (library.Bookmarks.Any(item => item.Url == link) || DefaultDial.Any(item => item.Link.Url == link)))
                        NewTab(link, foreground: false);
                    break;
                case "move-dial": MoveChromeDial(value); break;
                case "dial-navigate":
                    if (value.GetString() is { Length: <= 8192 } dialInput)
                    {
                        if (focused?.Data.Url.Length != 0)
                        {
                            if (active is { Data.Url.Length: 0 } blank) FocusTab(blank);
                            else if (comparison is { Data.Url.Length: 0 } otherBlank) FocusTab(otherBlank);
                            else return;
                        }
                        Navigate(dialInput);
                    }
                    break;
                case "new": NewTab(); break;
                case "private": new BrowserWindow(true).Show(); break;
                case "recent": ShowRecentlyClosed(); break;
                case "back": if (CurrentCore() is { CanGoBack: true } backCore) backCore.GoBack(); break;
                case "forward": if (CurrentCore() is { CanGoForward: true } forwardCore) forwardCore.GoForward(); break;
                case "reload": ReloadOrStop(); break;
                case "toggle-mute":
                    if (value.TryGetGuid(out var mutedId) && tabs.FirstOrDefault(t => t.InstanceId == mutedId) is { } audioTab)
                        ToggleAudio(audioTab);
                    break;
                case "find-query": UpdateFind(value); return;
                case "find-next": MoveFind(false); return;
                case "find-prev": MoveFind(true); return;
                case "find-close": CloseFind(); return;
                case "home": Navigate(preferences.Homepage); break;
                case "palette": ShowPalette(); break;
                case "customize-home": ShowDockTool("customize"); break;
                case "split": ShowSplitPicker(); break;
                case "bookmark": ToggleChromeBookmark(); break;
                case "add-shortcut": AddShortcut(); break;
                case "reader": ReaderView(); break;
                case "save-reading": SaveReading(); break;
                case "find": FindInPage(); break;
                case "zoom-in": Zoom(.1); break;
                case "zoom-out": Zoom(-.1); break;
                case "zoom-reset": ResetZoom(); break;
                case "minimize": SystemCommands.MinimizeWindow(this); break;
                case "maximize":
                    if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
                    else SystemCommands.MaximizeWindow(this);
                    break;
                case "drag-window": if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); break;
                case "close": Close(); break;
                case "restore":
                    if (active is { } tab) { tab.Failed = tab.HeldUnloaded = false; _ = EnsureView(tab); }
                    break;
            }
            ScheduleChromeState();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or System.Runtime.InteropServices.COMException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private void ToggleChromeBookmark()
    {
        if (isPrivate || focused is not { Data.Url.Length: > 0 } tab) return;
        if (library.Bookmarks.RemoveAll(link => link.Url == tab.Data.Url) == 0) Bookmark();
        else { status.Text = "Bookmark removed"; Changed(); }
    }

    private void AddWorkspace()
    {
        var name = Prompt("New workspace", "Workspace name");
        if (string.IsNullOrWhiteSpace(name) || workspaces.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        workspaces.Add(name);
        SwitchWorkspace(name);
    }

    private void OpenChromePanel(string? key)
    {
        switch (key)
        {
            case "workspaces": ShowWorkspaces(); break;
            case "bookmarks": ShowLibrary("Bookmarks"); break;
            case "reading": ShowLibrary("Reading list"); break;
            case "history": ShowLibrary("History"); break;
            case "downloads": ShowDownloads(); break;
            case "performance": ShowPerformance(); break;
            case "updates": CheckForUpdates(); break;
            case "credentials": ShowCredentials(); break;
            case "account": ShowAccounts(); break;
            case "settings":
                if (!isPrivate) ShowSettings();
                break;
            case "help": ShowPageMap(); break;
            case "site-controls":
                ShowActions("Site controls & media", [new("Site controls", "", ShowSiteControls), new("Media controls", "", ShowMedia)]);
                break;
        }
    }

    private string? PromptInChrome(string title, string label, string initial = "", bool confirmOnly = false, string submitLabel = "OK")
    {
        if (!chromeReady || closing || promptFrame is not null || siteAnswer != null) return null;
        var frame = new DispatcherFrame();
        promptFrame = frame;
        promptAnswer = null;
        chromeView?.Focus();
        SendChrome(new { type = "prompt", id = ++promptSequence, title, label, initial, confirmOnly, submitLabel });
        try
        {
            Dispatcher.PushFrame(frame);
            return promptAnswer?.Trim();
        }
        finally
        {
            promptAnswer = null;
            promptFrame = null;
        }
    }

    private void FinishChromePrompt(JsonElement value)
    {
        if (siteAnswer != null && value.GetProperty("id").GetInt32() == promptSequence)
        {
            siteAnswer.TrySetResult(value.GetProperty("answer").GetString());
            return;
        }
        if (promptFrame is null || !value.TryGetProperty("id", out var id) || !id.TryGetInt32(out int sequence) ||
            sequence != promptSequence || !value.TryGetProperty("answer", out var answer)) return;
        promptAnswer = answer.GetString();
        promptFrame.Continue = false;
    }

    private BrowserTab? FindChromeTab(JsonElement value)
        => value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id)
            ? tabs.FirstOrDefault(t => t.InstanceId == id && t.Data.Workspace == workspace) : null;

    private void MoveChromeTab(JsonElement value)
    {
        if (!value.TryGetProperty("from", out var from) || !value.TryGetProperty("to", out var to) ||
            FindChromeTab(from) is not { } source || FindChromeTab(to) is not { } target ||
            source == target || source.Data.Workspace != target.Data.Workspace) return;
        tabs.Remove(source);
        tabs.Insert(tabs.IndexOf(target), source);
        RefreshTabs();
        Changed();
    }

    private void SuggestChrome(JsonElement value)
    {
        if (!value.TryGetProperty("ticket", out var ticket) || !ticket.TryGetInt32(out int id) ||
            !value.TryGetProperty("query", out var text) || text.GetString() is not { Length: >= 2 and <= 8192 } query) return;
        var items = library.Bookmarks.Concat(library.History).Where(link => Matches(query, link.Title, link.Url))
            .DistinctBy(link => link.Url).Take(8).Select(link => new { title = link.Title, url = link.Url, bookmark = library.Bookmarks.Contains(link) });
        SendChrome(new { type = "suggestions", ticket = id, items });
    }

    private void ShowChromeTabMenu(JsonElement value)
    {
        if (!value.TryGetProperty("id", out var id) || FindChromeTab(id) is not { } tab ||
            !value.TryGetProperty("generation", out var version) || !version.TryGetInt32(out int generation)) return;
        var menu = TabMenu(tab);
        chromeMenuActions.Clear();
        chromeMenuGeneration = generation;
        var items = ReadChromeMenu(menu.Items);
        SendChrome(new { type = "tab-menu", generation, items });
    }

    private void ShowChromeDialMenu(JsonElement value)
    {
        if (!value.TryGetProperty("index", out var id) || !id.TryGetInt32(out int index) || index < 0 || index >= library.Bookmarks.Count ||
            !value.TryGetProperty("generation", out var version) || !version.TryGetInt32(out int generation)) return;
        var link = library.Bookmarks[index];
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open in background", () => NewTab(link.Url, false)));
        menu.Items.Add(Item("Bookmark options", () => ShowSavedLinkOptions(link, false, false)));
        menu.Items.Add(Item("Move earlier", () => MoveDial(link, -1)));
        menu.Items.Add(Item("Move later", () => MoveDial(link, 1)));
        menu.Items.Add(Item("Remove shortcut", () => { library.Bookmarks.Remove(link); Changed(); UpdateHost(); }));
        chromeMenuActions.Clear();
        chromeMenuGeneration = generation;
        var items = ReadChromeMenu(menu.Items);
        SendChrome(new { type = "tab-menu", generation, items });
    }

    private void MoveChromeDial(JsonElement value)
    {
        if (isPrivate || !value.TryGetProperty("from", out var from) || !value.TryGetProperty("to", out var to)) return;
        int start = library.Bookmarks.FindIndex(item => item.Url == from.GetString());
        int end = library.Bookmarks.FindIndex(item => item.Url == to.GetString());
        if (start >= 0 && end >= 0 && start != end) MoveDial(library.Bookmarks[start], end - start);
    }

    private List<object> ReadChromeMenu(ItemCollection entries)
    {
        var rows = new List<object>();
        foreach (var entry in entries)
        {
            if (entry is Separator)
            {
                rows.Add(new { separator = true });
                continue;
            }
            if (entry is not MenuItem item || item.Header is not string title) continue;
            var children = ReadChromeMenu(item.Items);
            int index = chromeMenuActions.Count;
            chromeMenuActions.Add(() => { if (item.IsEnabled && !item.HasItems) item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); });
            rows.Add(new { title, detail = item.InputGestureText, enabled = item.IsEnabled, checkable = item.IsCheckable,
                @checked = item.IsChecked, children, index, glyph = MenuGlyph(title) });
        }
        return rows;
    }

    private static string? MenuGlyph(string title) => title switch
    {
        "Pin tab" or "Unpin tab" => "push_pin", "Open in Split View" or "Close Split View" => "splitscreen_right",
        "Move to workspace" or "Move to group" => "folder", "Unload tab" => "bedtime", "Close tab" => "close", _ => null
    };

    private void RunChromeMenu(JsonElement value)
    {
        if (!GetChromeAction(value, chromeMenuGeneration, chromeMenuActions.Count, out int index)) return;
        var run = chromeMenuActions[index];
        chromeMenuActions.Clear();
        run();
    }

    private static bool GetChromeAction(JsonElement value, int expected, int count, out int index)
    {
        index = -1;
        return value.TryGetProperty("generation", out var generation) && generation.TryGetInt32(out int actual) && expected == actual &&
            value.TryGetProperty("index", out var item) && item.TryGetInt32(out index) && index >= 0 && index < count;
    }

    private void DisplayChromePanel(string title, IReadOnlyList<ActionRow> rows, string? help = null,
        bool live = false, string? empty = null, string? metrics = null)
    {
        bool sameLive = live && chromePanel is { Live: true } current && current.Title == title;
        if (!sameLive) CloseChromePanel(notify: false);
        int generation = sameLive ? chromePanel!.Generation : ++chromeGeneration;
        chromePanel = new Interaction(generation, title, rows, help, title == "Command palette", live, empty, metrics);
        if (chromePanel.Palette) chromeView?.Focus();
        var data = new
        {
            generation, title, help, palette = chromePanel.Palette, live, empty, metrics,
            rows = rows.Select((row, index) => new { title = row.Title, detail = row.Detail, index, options = row.Options is not null, kind = row.Kind })
        };
        SendChrome(new { type = "panel", data });
    }

    private void RunChromeRow(JsonElement value)
    {
        if (chromePanel is not { } panel || !GetChromeAction(value, panel.Generation, panel.Rows.Count, out int index)) return;
        var row = panel.Rows[index];
        var action = value.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.True
            ? row.Options : row.Run;
        if (action is null) return;
        if (!panel.Live) CloseChromePanel(notify: false);
        action();
    }

    private void CloseChromePanel(bool notify = true)
    {
        chromePanel = null;
        var onClose = chromePanelClosed;
        chromePanelClosed = null;
        onClose?.Invoke();
        if (notify) SendChrome(new { type = "closed" });
    }

    private void SetChromeLayout(JsonElement value)
    {
        if (!value.TryGetProperty("rect", out var box) || !TryChromeRect(box, out var bounds)) return;
        var cuts = new List<Rect>();
        if (value.TryGetProperty("cuts", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var cut in list.EnumerateArray().Take(5))
                if (TryChromeRect(cut, out var rectangle)) cuts.Add(rectangle);
        chromeBounds = bounds;
        chromeCuts = cuts;
        chromeCovered = value.TryGetProperty("covered", out var covered) && covered.ValueKind == JsonValueKind.True;
        extensionAnchor = value.TryGetProperty("extensionAnchor", out var anchor) && TryChromeRect(anchor, out var position)
            && position.Width > 0 ? position : Rect.Empty;
        PositionExtensionPopup();
        ApplyChromeLayout();
    }

    private static bool TryChromeRect(JsonElement element, out Rect rect)
    {
        rect = Rect.Empty;
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != 4) return false;
        var values = element.EnumerateArray().Select(part => part.GetDouble()).ToArray();
        if (values.Any(v => !double.IsFinite(v) || Math.Abs(v) > 16384) || values[2] < 0 || values[3] < 0) return false;
        rect = new Rect(values[0], values[1], values[2], values[3]);
        return true;
    }

    private void ApplyChromeLayout()
    {
        if (!htmlChrome) return;
        bool visible = (comparison is not null || active?.AccountView != null || active is { Data.Url.Length: > 0, View: not null, State: not ViewState.Restoring }) &&
            !chromeCovered && chromeBounds.Width > 0 && chromeBounds.Height > 0;
        viewport.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
        if (!visible) return;
        Canvas.SetLeft(viewport, chromeBounds.X);
        Canvas.SetTop(viewport, chromeBounds.Y);
        viewport.Width = chromeBounds.Width;
        viewport.Height = chromeBounds.Height;
        double radius = fullscreen || preferences.VerticalTabs ? 0 : 18;
        Geometry clip = new RectangleGeometry(new Rect(0, 0, viewport.Width, viewport.Height + radius), radius, radius);
        foreach (var cut in chromeCuts)
        {
            var local = cut;
            local.Offset(-chromeBounds.X, -chromeBounds.Y);
            clip = new CombinedGeometry(GeometryCombineMode.Exclude, clip, new RectangleGeometry(local));
        }
        viewport.Clip = clip;
    }
}
