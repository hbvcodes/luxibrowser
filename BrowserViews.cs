using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Luxi;

public partial class BrowserWindow
{
    private WebView2CompositionControl? warmPage;
    private Task? warmPageStartup;

    private static WebView2CompositionControl CreatePageView() => new()
    {
        // Unstyled documents expect a white paper background for their default black text.
        DefaultBackgroundColor = System.Drawing.Color.White,
        Visibility = Visibility.Hidden
    };

    private async Task InitializePageView(WebView2CompositionControl view)
    {
        var shared = await GetEnvironment();
        if (closing) return;
        knownEnvironments.Add(shared);
        var options = shared.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = isPrivate;
        await view.EnsureCoreWebView2Async(shared, options);
    }

    private async Task WarmFirstPage()
    {
        if (isPrivate || closing || warmPage is not null || tabs.Any(tab => tab.View is not null)) return;
        var view = CreatePageView();
        warmPage = view;
        viewport.Children.Add(view);
        var startup = InitializePageView(view);
        warmPageStartup = startup;
        try { await startup; }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException
            or WebView2RuntimeNotFoundException or IOException)
        {
            if (warmPage == view) DisposeWarmPage();
        }
    }

    private void DisposeWarmPage()
    {
        if (warmPage is not { } view) return;
        warmPage = null;
        warmPageStartup = null;
        viewport.Children.Remove(view);
        view.Dispose();
    }


    private ResourceMode EffectiveMode(BrowserTab tab)
    {
        if (tab.Data.Mode != ResourceMode.Default) return tab.Data.Mode;
        return Uri.TryCreate(tab.Data.Url, UriKind.Absolute, out var uri)
            && library.SiteModes.TryGetValue(uri.IdnHost, out var mode) ? mode : ResourceMode.Default;
    }

    private bool IsProtected(BrowserTab tab) => tab.Data.KeepRunning || EffectiveMode(tab) == ResourceMode.Performance;
    private static bool HasActivity(BrowserTab tab) => tab.Downloads > 0 || tab.View?.CoreWebView2?.IsDocumentPlayingAudio == true;

    private string Describe(BrowserTab tab)
    {
        if (InternalPageTitle(tab.Data.Url) is { } title) return title;
        var reasons = new List<string>();
        if (tab.Data.KeepRunning) reasons.Add("Keep running");
        if (EffectiveMode(tab) == ResourceMode.Performance) reasons.Add("Performance");
        if (HasActivity(tab)) reasons.Add("Audio or download");
        if (ReceivesNotifications(tab)) reasons.Add("Notifications");
        if (IsForeground(tab)) reasons.Add("Foreground");
        string state = tab.State == ViewState.Unloaded ? "Unloaded · reopens on selection" : tab.State.ToString();
        return reasons.Count == 0 ? state : state + " · " + string.Join(" · ", reasons);
    }

    private async Task EnsureView(BrowserTab tab)
    {
        if (tab.Data.Url == AccountUrl) { await EnsureAccount(tab); return; }
        if (closing || InternalPageTitle(tab.Data.Url) is not null || tab.HeldUnloaded || tab.Failed) return;
        if (tab.View is not null)
        {
            if (tab.State == ViewState.Suspended)
            {
                tab.View.CoreWebView2.Resume();
                tab.State = ViewState.Live;
                if (tab == focused) SyncAddress();
            }
            return;
        }

        var view = warmPage ?? CreatePageView();
        var startup = warmPageStartup;
        warmPage = null;
        warmPageStartup = null;
        tab.View = view;
        if (!viewport.Children.Contains(view)) viewport.Children.Add(view);
        tab.State = ViewState.Restoring;
        if (IsForeground(tab)) UpdateHost();
        try
        {
            await (startup ?? InitializePageView(view));
            if (tab.View != view || closing) return;
            ConfigureView(tab, view);
            view.ZoomFactor = Math.Clamp(tab.Data.Zoom, .25, 5);
            tab.State = ViewState.Live;
            if (IsForeground(tab)) UpdateHost();
            if (Uri.TryCreate(tab.Data.Url, UriKind.Absolute, out var uri) &&
                (uri.Scheme is "http" or "https" || (uri.IsFile && tab.LocalDocument == uri.AbsoluteUri)))
                view.CoreWebView2.Navigate(uri.AbsoluteUri);
            else NavigateTab(tab, "");
            RefreshTabs();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (tab.View != view || closing) return;
            if (environment?.IsFaulted == true)
            {
                if (ordinaryEnvironment == environment) ordinaryEnvironment = null;
                environment = null;
            }
            tab.Failed = true;
            DisposeView(tab);
            if (IsForeground(tab)) UpdateHost();
            status.Text = "WebView2 could not start. " + ex.Message;
        }
    }

    private readonly Dictionary<BrowserTab, (BrowserTab Parent, long Started)> popupLinks = new();

    private async Task OpenPopup(BrowserTab parent, WebView2CompositionControl source, CoreWebView2NewWindowRequestedEventArgs request)
    {
        request.Handled = true;
        var url = string.IsNullOrEmpty(request.Uri) ? "about:blank" : request.Uri;
        if (closing || parent.View != source || (url != "about:blank" &&
            (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))) return;

        using var deferral = request.GetDeferral();
        var view = CreatePageView();
        var child = new BrowserTab(new TabRecord { Workspace = parent.Data.Workspace, Url = url, Title = url })
        {
            View = view, State = ViewState.Live, RecordNextNavigation = true
        };
        popupLinks[child] = (parent, Environment.TickCount64);
        viewport.Children.Add(view);
        try
        {
            // WebView2 must perform the first navigation to preserve the opener and session context.
            await InitializePageView(view);
            if (closing || parent.View != source) return;
            ConfigureView(child, view);
            request.NewWindow = view.CoreWebView2;
            tabs.Add(child);
            SelectTab(child);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!closing) status.Text = "Could not open popup";
            Debug.WriteLine(ex);
        }
        finally
        {
            if (!tabs.Contains(child)) DisposeView(child);
        }
    }

    private void ConfigureView(BrowserTab tab, WebView2CompositionControl view)
    {
        var core = view.CoreWebView2;
        ConfigurePageIntegration(tab, core);
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsBuiltInErrorPageEnabled = true;
        core.Settings.AreDevToolsEnabled = false;
        ConfigurePasswords(core);
        core.IsMuted = tab.Data.Muted;
        core.IsMutedChanged += (_, _) =>
        {
            if (tab.View != view) return;
            tab.Data.Muted = core.IsMuted;
            ScheduleChromeState();
            Changed();
        };
        bool firstNavigation = true;
        bool restoring = !tab.RecordNextNavigation;
        tab.RecordNextNavigation = false;
        ulong? restoredNavigation = null;
        ulong? latestNavigation = null;
        long historyGeneration = searchHistoryGeneration;
        long browsingGeneration = browsingHistoryGeneration;
        core.NavigationStarting += (_, e) =>
        {
            if (e.Uri == "about:blank" && popupLinks.ContainsKey(tab)) return;
            if (tab.LocalDocument != null && Uri.TryCreate(e.Uri, UriKind.Absolute, out var file) &&
                file.IsFile && file.AbsoluteUri == tab.LocalDocument) return;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            {
                e.Cancel = true;
                return;
            }
            if (latestNavigation == e.NavigationId) return;
            latestNavigation = e.NavigationId;
            ForgetTabPreview(tab);
            tab.Loading = true;
            if (findOwner == tab) CloseFind();
            ScheduleChromeState();
            historyGeneration = searchHistoryGeneration;
            browsingGeneration = browsingHistoryGeneration;
            if (firstNavigation && restoring) restoredNavigation = e.NavigationId;
            firstNavigation = false;
        };
        core.SourceChanged += (_, change) =>
        {
            if (Uri.TryCreate(core.Source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            {
                if (change.IsNewDocument) ClearSiteUi(tab);
                tab.LocalDocument = null;
                if (tab.Data.Url != core.Source) ForgetTabPreview(tab);
                tab.Data.Url = core.Source;
                if (change.IsNewDocument) _ = RefreshNotificationPermission(tab, core);
            }
            if (tab == focused) SyncAddress();
            Changed();
        };
        core.HistoryChanged += (_, _) => { if (tab == focused) SyncAddress(); };
        core.DocumentTitleChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(core.DocumentTitle)) tab.Data.Title = core.DocumentTitle;
            RefreshTabs();
            Changed();
        };
        double restoreScroll = tab.Data.Scroll;
        core.NavigationCompleted += async (_, e) =>
        {
            if (tab.View != view) return;
            if (latestNavigation == e.NavigationId) tab.Loading = false;
            ScheduleChromeState();
            if (tab == focused)
            {
                SyncAddress();
                if (!e.IsSuccess && latestNavigation == e.NavigationId)
                    status.Text = e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled ? "Loading stopped" : "Page load failed · " + e.WebErrorStatus;
            }
            if (!e.IsSuccess) return;
            if (restoreScroll > 0)
            {
                var scroll = restoreScroll;
                restoreScroll = 0;
                try { await core.ExecuteScriptAsync("window.scrollTo(0," + JsonSerializer.Serialize(scroll) + ")"); }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            }
            if (!isPrivate && tab.View == view && latestNavigation == e.NavigationId &&
                restoredNavigation != e.NavigationId && browsingGeneration == browsingHistoryGeneration && tab.Data.Url.Length > 0)
            {
                bool search = IsSearchResult(tab.Data.Url);
                if (search && historyGeneration != searchHistoryGeneration) return;
                library.History.RemoveAll(link => link.Url == tab.Data.Url);
                library.History.Insert(0, new Link(tab.Data.Title, tab.Data.Url) { IsSearch = search });
                if (library.History.Count > 800) library.History.RemoveRange(800, library.History.Count - 800);
                Changed();
            }
        };
        core.NewWindowRequested += async (_, e) => await OpenPopup(tab, view, e);
        core.WindowCloseRequested += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (closing || tab.View != view || !popupLinks.TryGetValue(tab, out var link)) return;
            if (tab == active && link.Parent.Data.Workspace == workspace) SelectTab(link.Parent);
            CloseTabInternal(tab, false);
        });
        ConfigureSiteUi(tab, core);
        core.ContextMenuRequested += (_, e) =>
        {
            if (e.ContextMenuTarget.HasLinkUri && Uri.TryCreate(e.ContextMenuTarget.LinkUri, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https")
            {
                var compare = core.Environment.CreateContextMenuItem("Compare in Split View", null, CoreWebView2ContextMenuItemKind.Command);
                compare.CustomItemSelected += (_, _) => OpenComparison(NewTab(uri.AbsoluteUri, false));
                e.MenuItems.Insert(0, compare);
            }
            ShowPageMenu(e);
        };
        core.DownloadStarting += (_, e) =>
        {
            var operation = e.DownloadOperation;
            var suggestedName = Path.GetFileName(e.ResultFilePath);
            var deferral = e.GetDeferral();
            e.Handled = true;
            tab.Downloads++;
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    if (closing || ChooseDownloadPath(suggestedName) is not { } destination)
                    {
                        e.Cancel = true;
                        tab.Downloads--;
                        return;
                    }
                    e.ResultFilePath = destination;
                    string file = Path.GetFileName(destination);
                    var entry = new DownloadEntry(new DownloadRecord(Guid.NewGuid(), file, DateTimeOffset.Now,
                        CoreWebView2DownloadState.Interrupted, operation.BytesReceived, operation.TotalBytesToReceive, destination), operation);
                    Downloads.Insert(0, entry);
                    SaveDownload(entry.Record);
                    operation.StateChanged += DownloadStateChanged;
                    void DownloadStateChanged(object? sender, object args)
                    {
                        if (operation.State == CoreWebView2DownloadState.InProgress) return;
                        if (operation.State == CoreWebView2DownloadState.Interrupted &&
                            operation.InterruptReason == CoreWebView2DownloadInterruptReason.UserPaused && operation.CanResume)
                        { SendDownloads(); return; }
                        operation.StateChanged -= DownloadStateChanged;
                        entry.Record = entry.Record with
                        {
                            State = operation.State,
                            Bytes = operation.BytesReceived,
                            Total = operation.TotalBytesToReceive
                        };
                        entry.Operation = null;
                        tab.Downloads = Math.Max(0, tab.Downloads - 1);
                        SaveDownload(entry.Record);
                        SendDownloads();
                        status.Text = file + " · " + operation.State;
                    }
                    status.Text = "Downloading " + file;
                }
                finally { deferral.Complete(); }
            });
        };
        core.ContainsFullScreenElementChanged += (_, _) =>
        {
            if (!IsForeground(tab)) return;
            if (core.ContainsFullScreenElement && !fullscreen)
            {
                fullscreenFromPage = true;
                ToggleFullscreen();
            }
            else if (!core.ContainsFullScreenElement && fullscreenFromPage)
            {
                fullscreenFromPage = false;
                ToggleFullscreen();
            }
        };
        core.IsDocumentPlayingAudioChanged += (_, _) =>
        {
            if (tab.View != view) return;
            tab.Playing = core.IsDocumentPlayingAudio;
            ScheduleChromeState();
        };
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (tab.View != view || closing) return;
                tab.Failed = true;
                DisposeView(tab);
                if (IsForeground(tab)) UpdateHost();
                RefreshTabs();
            });
        };
        view.GotKeyboardFocus += (_, _) => FocusTab(tab);
        view.ZoomFactorChanged += (_, _) => { tab.Data.Zoom = view.ZoomFactor; ScheduleChromeState(); Changed(); };
    }

    private void DisposeView(BrowserTab tab)
    {
        if (findOwner == tab) CloseFind();
        tab.Playing = false;
        if (tab.AccountView is { } account)
        {
            tab.AccountView = null;
            viewport.Children.Remove(account);
            account.Dispose();
        }
        ClearSiteUi(tab);
        popupLinks.Remove(tab);
        foreach (var child in popupLinks.Where(pair => pair.Value.Parent == tab).Select(pair => pair.Key).ToArray())
            popupLinks.Remove(child);
        tab.Loading = false;
        var view = tab.View;
        tab.View = null;
        tab.State = ViewState.Unloaded;
        if (view is null) return;
        viewport.Children.Remove(view);
        view.Dispose();
    }

    private bool Eligible(BrowserTab tab) => !tab.Loading && !IsForeground(tab) && !IsProtected(tab) && !HasActivity(tab) && !ReceivesNotifications(tab)
        && !popupLinks.Any(pair => (pair.Key == tab || pair.Value.Parent == tab)
            && Environment.TickCount64 - pair.Value.Started < 600_000);

    private async Task Sweep()
    {
        if (sweeping || closing) return;
        sweeping = true;
        try
        {
            var now = DateTime.UtcNow;
            int idle = Math.Clamp(preferences.IdleSeconds, 5, 3600);
            int cap = Math.Clamp(preferences.LiveCap, 1, 20);
            bool changed = false;
            var candidates = tabs.Where(t => t.State is ViewState.Live or ViewState.Suspended && Eligible(t))
                .OrderBy(t => EffectiveMode(t) == ResourceMode.MemorySaver ? 0 : 1).ThenBy(t => t.LastActive).ToArray();
            int ordinaryCount = tabs.Count(t => t.View is not null && !IsProtected(t) && !HasActivity(t) && !ReceivesNotifications(t));
            foreach (var tab in tabs.Where(t => t.State == ViewState.Live && t.View?.CoreWebView2 is not null))
            {
                var core = tab.View!.CoreWebView2;
                var target = !IsForeground(tab) && EffectiveMode(tab) == ResourceMode.MemorySaver
                    ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
                if (core.MemoryUsageTargetLevel != target) core.MemoryUsageTargetLevel = target;
            }
            foreach (var tab in candidates)
            {
                if (closing) break;
                var view = tab.View;
                if (view?.CoreWebView2 is not { } core || !Eligible(tab)) continue;
                int threshold = EffectiveMode(tab) == ResourceMode.MemorySaver ? Math.Max(5, idle / 3) : idle;
                bool overCap = ordinaryCount > cap && now - tab.LastActive >= TimeSpan.FromSeconds(Math.Min(15, threshold));
                if (tab.State == ViewState.Suspended && (overCap || (preferences.LowMemory && now - tab.LastActive > TimeSpan.FromSeconds(threshold * 2))))
                {
                    await RememberScroll(tab, view);
                    if (tab.View == view && Eligible(tab) && !closing)
                    {
                        DisposeView(tab);
                        ordinaryCount--;
                        changed = true;
                    }
                    continue;
                }
                if (tab.State != ViewState.Live || (!overCap && now - tab.LastActive < TimeSpan.FromSeconds(threshold))) continue;
                await RememberScroll(tab, view);
                if (tab.View != view || !Eligible(tab) || closing) continue;
                view.Visibility = Visibility.Hidden;
                bool suspended = await core.TrySuspendAsync();
                if (tab.View != view || !suspended) continue;
                if (Eligible(tab))
                {
                    tab.State = ViewState.Suspended;
                    changed = true;
                }
                else core.Resume();
            }
            if (changed) { RefreshTabs(); Changed(); }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine(ex);
        }
        finally { sweeping = false; }
    }

    private static async Task RememberScroll(BrowserTab tab, WebView2CompositionControl view)
    {
        if (tab.State != ViewState.Live) return;
        try
        {
            var value = await view.ExecuteScriptAsync("window.scrollY").WaitAsync(TimeSpan.FromSeconds(1));
            if (double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out double offset) && tab.View == view)
                tab.Data.Scroll = Math.Max(0, offset);
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }

    private async void ManualUnload(BrowserTab tab)
    {
        if (IsProtected(tab) || HasActivity(tab))
        {
            if (PromptInChrome("Unload tab?", "This stops background work, playback and downloads.", confirmOnly: true, submitLabel: "Unload") == null) return;
        }
        tab.HeldUnloaded = true;
        var view = tab.View;
        if (view is not null) await RememberScroll(tab, view);
        if (!tab.HeldUnloaded || tab.View != view) return;
        DisposeView(tab);
        if (IsForeground(tab)) UpdateHost();
        RefreshTabs();
        Changed();
    }

    private void OpenComparison(BrowserTab tab)
    {
        if (active == tab || tab.Data.Workspace != workspace) return;
        comparison = tab;
        focused = tab;
        tab.HeldUnloaded = tab.Failed = false;
        UpdateHost();
        RefreshTabs();
        _ = EnsureView(tab);
        if (tab.Data.Url.Length == 0) FocusSpeedDial();
    }

    private void SwapPanes()
    {
        if (comparison == null || active == null) return;
        (active, comparison) = (comparison, active);
        splitRatio = 1 - splitRatio;
        UpdateHost();
        RefreshTabs();
        Changed();
    }

    private void CloseComparison()
    {
        comparison = null;
        focused = active;
        UpdateHost();
        RefreshTabs();
    }

    private void ToggleFullscreen()
    {
        fullscreen = !fullscreen;
        if (fullscreen)
        {
            CloseDrawer();
            CloseChromePanel();
            previousWindowState = WindowState;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            if (!htmlChrome) WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = previousWindowState;
            fullscreenFromPage = false;
        }
        header.Visibility = ((Border)status.Parent).Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
        RebuildLayout();
        ScheduleChromeState();
    }
}
