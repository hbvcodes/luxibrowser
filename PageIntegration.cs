using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Luxi;

public partial class BrowserWindow
{
    private static readonly Lazy<string> PageIntegration = new(() =>
    {
        using var reader = new StreamReader(typeof(BrowserWindow).Assembly.GetManifestResourceStream("Luxi.PageIntegration.js")!);
        return reader.ReadToEnd();
    });
    private long lastLoginOffer = -60000;
    private long lastStoreRequest = -2000;
    private string? offeredOrigin;

    private void ConfigurePageIntegration(BrowserTab tab, CoreWebView2 core)
    {
        core.Settings.IsWebMessageEnabled = !isPrivate;
        core.DOMContentLoaded += async (_, _) =>
        {
            try
            {
                await core.ExecuteScriptAsync(PageIntegration.Value);
                RefreshListing(core);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        };
        core.SourceChanged += (_, _) => RefreshListing(core);
        if (isPrivate) return;
        core.WebMessageReceived += (_, e) =>
        {
            if (closing || focused != tab || tab.View?.CoreWebView2 != core || !IsActive ||
                !e.Source.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                SiteOrigin(e.Source) != SiteOrigin(core.Source)) return;
            long now = Environment.TickCount64;
            switch (e.WebMessageAsJson)
            {
                case "\"luxi-install-listing\"":
                    if (now - lastStoreRequest < 2000 || CurrentStoreListing is not { } id ||
                        ChromeStorePackage.ParseListing(e.Source) != id || ChromeStorePackage.ParseListing(core.Source) != id) return;
                    lastStoreRequest = now;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!closing && tab == focused && CurrentStoreListing == id) UseCurrentStoreListing();
                    }));
                    break;
                case "\"luxi-login-form\"":
                    if (!credentialSettings.Value.OfferToSavePasswords || now - lastLoginOffer < 60000) return;
                    lastLoginOffer = now;
                    offeredOrigin = SiteOrigin(e.Source);
                    SendChrome(new { type="notice", id=-1, origin=offeredOrigin, title="Save a login to Account?",
                        body="Open Luxi to enter and sync your login.", sticky=false });
                    break;
            }
        };
    }

    private void AcceptLoginOffer()
    {
        if (offeredOrigin == null || isPrivate || Environment.TickCount64 - lastLoginOffer > 60000) return;
        accountSite = offeredOrigin;
        offeredOrigin = null;
        pendingLogin = true;
        ShowAccounts();
    }

    private readonly HashSet<string> installedListings = new();

    private async void RefreshListing(CoreWebView2? core)
    {
        if (closing || isPrivate || core == null) return;
        try
        {
            if (ChromeStorePackage.ParseListing(core.Source) is not { } id) return;
            bool installed = (await core.Profile.GetBrowserExtensionsAsync()).Any(item => item.Id == id);
            if (closing || ChromeStorePackage.ParseListing(core.Source) != id) return;
            if (installed) installedListings.Add(id);
            else installedListings.Remove(id);
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new {type="luxi-listing",
                installed, busy=storeImportBusy}));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }
}
