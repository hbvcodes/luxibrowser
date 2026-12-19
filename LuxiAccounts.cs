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
    private Window? accountWindow;
    private WebView2CompositionControl? accountsView;
    private bool offeredAccount;

    private void OfferAccount()
    {
        if (isPrivate || closing || offeredAccount || receiptOpen || File.Exists(Path.Combine(BrowserStore.Root, "account-offer.v2"))) return;
        offeredAccount = true;
        Dispatcher.BeginInvoke(new Action(ShowAccounts));
    }

    private async void ShowAccounts()
    {
        if (isPrivate || closing) return;
        if (accountWindow != null) { accountWindow.Activate(); return; }
        var view = new WebView2CompositionControl { DefaultBackgroundColor = System.Drawing.Color.FromArgb(5,5,7) };
        var window = new Window
        {
            Title = "Account", Owner = this, Icon = Icon, Content = view,
            Width = 760, Height = 660, MinWidth = 460, MinHeight = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        StyleCaption(window);
        accountWindow = window;
        accountsView = view;
        window.Closed += (_, _) => { accountWindow = null; accountsView = null; view.Dispose(); };
        window.Show();
        try
        {
            var env = await GetChromeEnvironment();
            if (accountWindow != window) return;
            var options = env.CreateCoreWebView2ControllerOptions();
            options.ProfileName = "LuxiAccounts";
            options.IsInPrivateModeEnabled = true;
            await view.EnsureCoreWebView2Async(env, options);
            if (accountWindow != window) return;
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
                if (closing || window != accountWindow || e.Source != AccountsAddress) return;
                using var msg = JsonDocument.Parse(e.WebMessageAsJson);
                var root = msg.RootElement;
                int id = root.GetProperty("id").GetInt32();
                void Reply(object? value, bool failed = false) =>
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, value, failed }));
                try
                {
                    switch (root.GetProperty("op").GetString())
                    {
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
                            Reply(Uri.TryCreate(focused?.Data.Url, UriKind.Absolute, out var current) &&
                                current.Scheme is "https" or "http" ? SiteOrigin(current.AbsoluteUri) : "");
                            break;
                        case "open":
                            if (Uri.TryCreate(root.GetProperty("value").GetString(), UriKind.Absolute, out var url)
                                && url.Scheme is "http" or "https" && url.UserInfo.Length == 0)
                            { NewTab(url.AbsoluteUri); window.Close(); }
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
                        case "close": window.Close(); break;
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
            if (window == accountWindow) { window.Close(); status.Text = "Could not open Luxi Account."; }
        }
    }

    private static string? ReadSession()
    {
        var path = Path.Combine(BrowserStore.Root, SessionFile);
        if (!File.Exists(path)) return null;
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(path)), null, DataProtectionScope.CurrentUser));
    }
}
