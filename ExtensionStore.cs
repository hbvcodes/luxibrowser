using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;

namespace Luxi;

public partial class BrowserWindow
{
    private const string ExtensionStoreUrl = "luxi://extensions";
    private static bool installingStorePackage;
    private string storeImportStatus = "";
    private bool storeImportBusy;

    private static bool IsStoreTab(BrowserTab? tab) => tab?.Data.Url == ExtensionStoreUrl;
    private bool IsStoreVisible => IsStoreTab(active) || IsStoreTab(comparison);

    private static string? InternalPageTitle(string url) => url switch
    {
        "" => "Speed Dial",
        AccountUrl => "Account",
        ExtensionStoreUrl => "Extensions Store",
        DownloadsUrl => "Downloads",
        _ => null
    };

    private void OpenExtensionStore()
    {
        var tab = tabs.FirstOrDefault(tab => IsStoreTab(tab) && tab.Data.Workspace == workspace);
        if (tab is null) NewTab(ExtensionStoreUrl);
        else SelectTab(tab);
    }

    private void BrowseChromeWebStore() => NewTab(ChromeStorePackage.StoreAddress);

    private string? CurrentStoreListing => focused is { } tab &&
        Uri.TryCreate(tab.Data.Url, UriKind.Absolute, out _) ? ChromeStorePackage.ParseListing(tab.Data.Url) : null;

    private void UseCurrentStoreListing()
    {
        if (isPrivate || CurrentStoreListing is not { } id) return;
        if (installedListings.Contains(id)) OpenStoreExtensionDetails(id);
        else StartStoreImport(id);
    }

    private void OpenStoreExtensionDetails(string id) => RunExtensionAction(async () =>
    {
        var extension = await WithExtensionProfile(async profile =>
            (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(extension => extension.Id == id));
        if (closing) return;
        if (extension is not null) ShowExtensionDetails(extension.Id, extension.Name, extension.IsEnabled);
        else await RefreshExtensions();
    });

    private void ImportStoreExtension()
    {
        if (managingExtensions || closing || isPrivate) return;
        var address = focused?.Data.Url ?? "";
        string? input = Prompt("Add extension", "Chrome Web Store link or extension ID",
            ChromeStorePackage.ParseListing(address) is null ? "" : address);
        if (input is null || closing) return;
        if (ChromeStorePackage.ParseListing(input) is not { } id)
        {
            ShowStoreImportResult("Enter a Chrome Web Store extension listing URL or a valid extension ID.");
            return;
        }
        StartStoreImport(id);
    }

    private async void StartStoreImport(string id)
    {
        if (managingExtensions || closing || isPrivate) return;
        managingExtensions = storeImportBusy = true;
        ShowStoreImportResult("Checking extension…");
        try
        {
            var name = await InstallStorePackage(id);
            if (!closing) ShowStoreImportResult(name is null ? "" : name + " installed.");
        }
        catch (Exception ex) when (IsStoreException(ex))
        {
            if (!closing) ShowStoreImportResult(StoreError(ex));
        }
        finally
        {
            managingExtensions = storeImportBusy = false;
            if (!closing) foreach (var tab in tabs) RefreshListing(tab.View?.CoreWebView2);
            if (!closing) ScheduleChromeState();
        }
    }

    private void ShowStoreImportResult(string message)
    {
        storeImportStatus = message;
        RefreshListing(CurrentCore());
        if (!IsStoreVisible) status.Text = message;
        ScheduleChromeState();
    }

    private async Task<string?> InstallStorePackage(string id)
    {
        if (installingStorePackage)
            throw new InvalidOperationException("An extension is already being installed in another Luxi window.");
        installingStorePackage = true;
        string folder = Path.Combine(ImportRoot, Guid.NewGuid().ToString("N"));
        bool registered = false;
        try
        {
            var existing = await WithExtensionProfile(async profile =>
                (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(extension => extension.Id == id)?.Name);
            if (existing is not null) return existing;

            var shared = await GetEnvironment();
            await ChromeStorePackage.DownloadAndExtract(id, shared.BrowserVersionString, folder);
            ObjectDisposedException.ThrowIf(closing, this);
            var manifest = ReadExtensionManifest(folder);
            string title = "Install " + manifest.Name + "?";
            string permissions = ExtensionPermissionSummary(manifest);
            bool accepted = htmlChrome
                ? PromptInChrome(title, permissions, confirmOnly: true, submitLabel: "Add to Luxi") is not null
                : LuxiDialog(this, permissions, title, "Add to Luxi");
            if (!accepted) return null;
            var name = await WithExtensionProfile(async profile =>
            {
                var extension = await profile.AddBrowserExtensionAsync(folder);
                if (extension.Id != id)
                {
                    await extension.RemoveAsync();
                    throw new InvalidDataException("The extension registered with an unexpected ID.");
                }
                registered = true;
                return extension.Name;
            });
            library.ExtensionFolders.TryGetValue(id, out string? previous);
            library.ExtensionFolders[id] = folder;
            Changed();
            DeleteImport(previous);
            return name;
        }
        finally
        {
            installingStorePackage = false;
            if (!registered) DeleteImport(folder);
        }
    }

    private static bool IsStoreException(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
        or JsonException or InvalidOperationException or ArgumentException or COMException or HttpRequestException
        or OperationCanceledException or CryptographicException;

    private static string StoreError(Exception ex) => ex switch
    {
        HttpRequestException or OperationCanceledException => "Could not download the extension from the Chrome Web Store.",
        COMException => "WebView2 could not load this extension. Its manifest or required browser APIs may be unsupported.",
        _ => ex.Message
    };
}
