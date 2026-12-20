using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Luxi;

public partial class BrowserWindow
{
    private const string SessionFile = "luxi-account.v2";
    private const string AccountsAddress = "https://accounts.luxi.invalid/accounts/index.html";
    private const string AccountUrl = "luxi://account";
    private bool offeredAccount;
    private bool lightTheme;
    private string accountSite = "";
    private bool pendingLogin;

    private void OfferAccount()
    {
        if (isPrivate || closing || offeredAccount || receiptOpen || File.Exists(Path.Combine(BrowserStore.Root, "account-offer.v2"))) return;
        offeredAccount = true;
        Dispatcher.BeginInvoke(new Action(ShowAccounts));
    }

    private void ShowAccounts()
    {
        if (closing || isPrivate) return;
        if (!pendingLogin && focused is { } source && source.Data.Url != AccountUrl)
            accountSite = SiteOrigin(source.Data.Url) is { } site && site != "Unknown origin" ? site : "";
        var existing = tabs.FirstOrDefault(t => t.Data.Url == AccountUrl && t.Data.Workspace == workspace);
        if (existing == null) NewTab(AccountUrl);
        else
        {
            SelectTab(existing);
            if (pendingLogin && existing.AccountView?.CoreWebView2 is { } core)
                core.PostWebMessageAsJson("{\"type\":\"login\"}");
        }
    }

    private async Task EnsureAccount(BrowserTab tab)
    {
        if (isPrivate || closing || tab.AccountView != null) return;
        var view = new WebView2CompositionControl { DefaultBackgroundColor = System.Drawing.Color.FromArgb(5,5,7) };
        tab.AccountView = view;
        view.GotKeyboardFocus += (_, _) => FocusTab(tab);
        viewport.Children.Add(view);
        UpdateHost();
        try
        {
            var env = await GetChromeEnvironment();
            if (tab.AccountView != view || closing) return;
            var options = env.CreateCoreWebView2ControllerOptions();
            options.ProfileName = "LuxiAccounts";
            options.IsInPrivateModeEnabled = true;
            await view.EnsureCoreWebView2Async(env, options);
            if (tab.AccountView != view || closing) return;
            var core = view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = core.Settings.IsGeneralAutofillEnabled = false;
            core.NavigationStarting += (_, e) => e.Cancel = e.Uri != AccountsAddress;
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.SetVirtualHostNameToFolderMapping("accounts.luxi.invalid",
                Path.Combine(AppContext.BaseDirectory,"Assets","Chrome"), CoreWebView2HostResourceAccessKind.Deny);
            core.WebMessageReceived += (_, e) =>
            {
                if (closing || tab.AccountView != view || e.Source != AccountsAddress) return;
                using var msg = JsonDocument.Parse(e.WebMessageAsJson);
                var root = msg.RootElement;
                int id = root.GetProperty("id").GetInt32();
                void Reply(object? value, bool failed = false) =>
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, value, failed }));
                try
                {
                    switch (root.GetProperty("op").GetString())
                    {
                        case "theme": Reply(lightTheme); break;
                        case "read":
                            BrowserStore.WriteAtomic("account-offer.v2", "seen", false);
                            Reply(ReadSession()); break;
                        case "write":
                            var value = root.GetProperty("value").GetString()!;
                            var expected = root.GetProperty("previous").GetString();
                            if (value.Length > 16384) { Reply(null, true); break; }
                            using (var gate = new Mutex(false, @"Local\Luxi.Account.Write.v2"))
                            {
                                try { if (!gate.WaitOne(0)) { Reply(null, true); break; } }
                                catch (AbandonedMutexException) { }
                                try
                                {
                                    if (ReadSession() != expected) { Reply(null, true); break; }
                                    var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
                                    BrowserStore.WriteAtomic(SessionFile, Convert.ToBase64String(data), false);
                                    Reply(true);
                                }
                                finally { gate.ReleaseMutex(); }
                            }
                            break;
                        case "library": Reply(new { history = library.History, bookmarks = library.Bookmarks }); break;
                        case "site":
                            Reply(accountSite);
                            break;
                        case "login":
                            Reply(pendingLogin ? accountSite : "");
                            pendingLogin = false;
                            break;
                        case "open":
                            if (Uri.TryCreate(root.GetProperty("value").GetString(), UriKind.Absolute, out var url)
                                && url.Scheme is "http" or "https" && url.UserInfo.Length == 0)
                            { NewTab(url.AbsoluteUri); }
                            break;
                        case "restore":
                            foreach (var key in new[] { "history", "bookmarks" })
                            {
                                var list = key == "history" ? library.History : library.Bookmarks;
                                var urls = list.Select(l => l.Url).ToHashSet();
                                foreach (var item in root.GetProperty("value").GetProperty(key).EnumerateArray().Take(5000))
                                {
                                    var link = item.Deserialize<Link>();
                                    if (link?.Title is not { Length: <= 2048 } || link.Url is not { Length: <= 16384 } ||
                                        !Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) ||
                                        uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || !urls.Add(link.Url)) continue;
                                    list.Add(link);
                                }
                            }
                            Changed(); Reply(true); break;
                        default: Reply(null, true); break;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or FormatException or JsonException)
                { Reply(null, true); }
            };
            core.Navigate(AccountsAddress);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Runtime.InteropServices.COMException)
        {
            if (tab.AccountView == view) { DisposeView(tab); tab.Failed = true; UpdateHost(); status.Text = "Could not open Account."; }
        }
    }

    private static string? ReadSession()
    {
        var path = Path.Combine(BrowserStore.Root, SessionFile);
        if (!File.Exists(path)) return null;
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(path)), null, DataProtectionScope.CurrentUser));
    }
}
