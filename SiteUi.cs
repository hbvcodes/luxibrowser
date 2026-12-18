using Microsoft.Web.WebView2.Core;
using System.Windows.Controls;
using System.Runtime.InteropServices;

namespace Luxi;

public partial class BrowserWindow
{
    private TaskCompletionSource<string?>? siteAnswer;
    private BrowserTab? requestingTab;
    private readonly Dictionary<int, (BrowserTab Tab, CoreWebView2Notification Notice, string Origin, string Tag)> notices = new();
    private int noticeId;

    private static string SiteOrigin(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https"
            ? u.Scheme + "://" + u.IdnHost + (u.IsDefaultPort ? "" : ":" + u.Port) : "Unknown origin";

    private async Task<string?> AskSite(BrowserTab tab, string origin, string title, string label,
        string submitLabel, string cancel, string? input = null)
    {
        if (!chromeReady || closing || promptFrame != null || siteAnswer != null || tab != focused) return null;
        requestingTab = tab;
        siteAnswer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            chromeView?.Focus();
            SendChrome(new { type = "prompt", id = ++promptSequence, origin, title, label,
                initial = input ?? "", confirmOnly = input == null, submitLabel, cancel });
            return await siteAnswer.Task;
        }
        finally { requestingTab = null; siteAnswer = null; }
    }

    private void CancelSitePrompt(BrowserTab tab)
    {
        if (tab != requestingTab || siteAnswer == null) return;
        siteAnswer.TrySetResult(null);
        SendChrome(new { type = "cancel-site", id = promptSequence });
    }

    private void ClearSiteUi(BrowserTab tab)
    {
        CancelSitePrompt(tab);
        foreach (var id in notices.Where(p => p.Value.Tab == tab).Select(p => p.Key).ToArray()) EndNotice(id);
    }

    private void ConfigureSiteUi(BrowserTab tab, CoreWebView2 core)
    {
        core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;
        core.NavigationStarting += (_, _) => CancelSitePrompt(tab);
        core.PermissionRequested += async (_, e) =>
        {
            using var deferral = e.GetDeferral();
            try
            {
                e.SavesInProfile = false;
                e.State = CoreWebView2PermissionState.Deny;
                var kind = e.PermissionKind;
                string origin = SiteOrigin(e.Uri);
                if (!IsVisible || WindowState == System.Windows.WindowState.Minimized ||
                    origin == "Unknown origin" || kind == CoreWebView2PermissionKind.UnknownPermission ||
                    (!e.IsUserInitiated && (kind != CoreWebView2PermissionKind.Notifications || origin != SiteOrigin(core.Source)))) return;
                string action = kind switch
                {
                    CoreWebView2PermissionKind.Notifications => "send notifications",
                    CoreWebView2PermissionKind.Camera => "use your camera",
                    CoreWebView2PermissionKind.Microphone => "use your microphone",
                    CoreWebView2PermissionKind.Geolocation => "see your location",
                    CoreWebView2PermissionKind.ClipboardRead => "read your clipboard",
                    CoreWebView2PermissionKind.FileReadWrite => "read and change files",
                    CoreWebView2PermissionKind.MultipleAutomaticDownloads => "download multiple files",
                    _ => "use " + System.Text.RegularExpressions.Regex.Replace(kind.ToString(), "([a-z])([A-Z])", "$1 $2").ToLowerInvariant()
                };
                var answer = await AskSite(tab, origin, "Allow this site to " + action + "?",
                    isPrivate ? "Private browsing · This choice won’t be saved." : "Change this later in Site controls.", "Allow", "Not now");
                if (answer != null && tab == focused && !closing && tab.View?.CoreWebView2 == core)
                {
                    e.State = CoreWebView2PermissionState.Allow;
                    e.SavesInProfile = !isPrivate;
                    if (kind == CoreWebView2PermissionKind.Notifications) SetNotificationOrigin(origin, true);
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
        };

        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.ScriptDialogOpening += async (_, e) =>
        {
            using var deferral = e.GetDeferral();
            try
            {
                var kind = e.Kind;
                bool leave = kind == CoreWebView2ScriptDialogKind.Beforeunload;
                var result = await AskSite(tab, SiteOrigin(e.Uri), leave ? "Leave this page?" : "Message from this site",
                    leave ? "Changes you made may not be saved." : e.Message, leave ? "Leave" : "OK",
                    leave ? "Stay" : "Cancel", kind == CoreWebView2ScriptDialogKind.Prompt ? e.DefaultText ?? "" : null);
                if (result == null || closing) return;
                if (kind == CoreWebView2ScriptDialogKind.Prompt) e.ResultText = result;
                e.Accept();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
        };

        core.NotificationReceived += (_, e) =>
        {
            if (!chromeReady || closing) return;
            var n = e.Notification;
            var origin = SiteOrigin(e.SenderOrigin);
            var tag = n.Tag;
            e.Handled = true;
            if (!string.IsNullOrEmpty(tag))
                foreach (var old in notices.Where(p => p.Value.Origin == origin && p.Value.Tag == tag).Select(p => p.Key).ToArray())
                    EndNotice(old);
            while (notices.Count >= 3) EndNotice(notices.Keys.Min());
            int id = ++noticeId;
            notices[id] = (tab, n, origin, tag);
            n.CloseRequested += (_, _) => EndNotice(id, fromSite: true);
            if (!isPrivate && (!IsVisible || WindowState == System.Windows.WindowState.Minimized || (ShowInTaskbar && !IsActive)))
                ShowDesktopNotice(id, origin, n.Title, n.Body, n.RequiresInteraction);
            else
                SendChrome(new { type = "notice", id, origin, title = n.Title, body = n.Body, sticky = n.RequiresInteraction });
            n.ReportShown();
        };
    }

    private void EndNotice(int id, bool clicked = false, bool fromSite = false)
    {
        if (!notices.Remove(id, out var item)) return;
        if (desktopNotices.Remove(id, out var card))
        {
            card.Close();
            PositionDesktopNotices();
        }
        SendChrome(new { type = "notice", id, remove = true });
        try
        {
            if (clicked && !closing && tabs.Contains(item.Tab))
            {
                RestoreBrowser();
                SelectTab(item.Tab);
                item.Notice.ReportClicked();
            }
            if (!fromSite) item.Notice.ReportClosed();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException) { }
    }

    private void ShowPageMenu(CoreWebView2ContextMenuRequestedEventArgs args)
    {
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        void Populate(ItemCollection target, IList<CoreWebView2ContextMenuItem> source)
        {
            foreach (var option in source)
            {
                if (option.Kind == CoreWebView2ContextMenuItemKind.Separator) { target.Add(new Separator()); continue; }
                var row = new MenuItem { Header = option.Label.Replace("&", "").Replace("_", "__"),
                    IsEnabled = option.IsEnabled, IsChecked = option.IsChecked, InputGestureText = option.ShortcutKeyDescription };
                if (option.Kind == CoreWebView2ContextMenuItemKind.Submenu) Populate(row.Items, option.Children);
                else row.Click += (_, _) => args.SelectedCommandId = option.CommandId;
                target.Add(row);
            }
        }
        Populate(menu.Items, args.MenuItems);
        if (menu.Items.Count == 0) return;
        var deferral = args.GetDeferral();
        args.Handled = true;
        menu.Closed += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(deferral.Complete));
        menu.IsOpen = true;
    }
}
