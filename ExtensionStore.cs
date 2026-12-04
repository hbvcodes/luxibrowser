using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private const string ExtensionStoreUrl = "luxi://extensions";
    private static bool installingStorePackage;
    private string browsecState = "available";
    private string browsecStatus = "";
    private string storeImportStatus = "";
    private bool storeImportBusy;
    private const string ChatGptPreviewHelp = "Luxi can open the official extension panel. Sign-in and tab control are unverified in Luxi. OpenAI’s desktop connection requires a supported browser.";

    private static bool IsStoreTab(BrowserTab? tab) => tab?.Data.Url == ExtensionStoreUrl;
    private bool IsStoreVisible => IsStoreTab(active) || IsStoreTab(comparison);

    private static string? InternalPageTitle(string url) => url switch
    {
        "" => "Speed Dial",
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

    private void SetBrowsecState(bool? enabled)
    {
        browsecState = enabled switch { true => "installed", false => "disabled", null => "available" };
        browsecStatus = enabled switch
        {
            true => "Installed in this Luxi profile.",
            false => "Browsec is disabled in this Luxi profile.",
            null => ""
        };
    }

    private void RefreshExtensionStore() => RunStoreAction(async () =>
    {
        SetBrowsecState(await WithExtensionProfile(async profile =>
            (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(extension => extension.Id == ChromeStorePackage.BrowsecId)?.IsEnabled));
    });

    private void UseBrowsec() => RunStoreAction(async () =>
    {
        bool installed = await WithExtensionProfile(async profile =>
        {
            var extension = (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(item => item.Id == ChromeStorePackage.BrowsecId);
            if (extension is null) return false;
            if (!extension.IsEnabled) await extension.EnableAsync(true);
            return true;
        });

        if (!installed)
        {
            browsecStatus = "Downloading and verifying Browsec from the Chrome Web Store…";
            ScheduleChromeState();
            if (await InstallStorePackage(ChromeStorePackage.BrowsecId) is null)
            {
                browsecStatus = "";
                return;
            }
        }

        SetBrowsecState(true);
        string? popup = library.ExtensionFolders.TryGetValue(ChromeStorePackage.BrowsecId, out string? folder)
            ? ReadExtensionManifest(folder).PopupPage : "popup/popup.html";
        if (popup is null) throw new InvalidOperationException("Browsec does not declare a controls page.");
        await OpenExtensionControls(ChromeStorePackage.BrowsecId, "Browsec VPN", popup);
    });

    private void BrowseChromeWebStore() => NewTab(ChromeStorePackage.StoreAddress);

    private string? CurrentStoreListing => focused is { } tab &&
        Uri.TryCreate(tab.Data.Url, UriKind.Absolute, out _) ? ChromeStorePackage.ParseListing(tab.Data.Url) : null;

    private void UseCurrentStoreListing()
    {
        if (isPrivate || CurrentStoreListing is not { } id) return;
        if (library.ExtensionFolders.ContainsKey(id)) OpenStoreExtensionDetails(id);
        else if (id == ChromeStorePackage.ChatGptBrowserControlId) ShowChatGptPreview();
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
        string? input = PromptInChrome("Install from Chrome Web Store", "Paste an extension listing URL or its 32-character extension ID.",
            ChromeStorePackage.ParseListing(address) is null ? "" : address);
        if (input is null || closing) return;
        if (ChromeStorePackage.ParseListing(input) is not { } id)
        {
            ShowStoreImportResult("Enter a Chrome Web Store extension listing URL or a valid extension ID.");
            return;
        }
        if (id == ChromeStorePackage.ChatGptBrowserControlId) ShowChatGptPreview();
        else StartStoreImport(id);
    }

    private async void StartStoreImport(string id)
    {
        if (managingExtensions || closing || isPrivate) return;
        if (id == ChromeStorePackage.BrowsecId) { UseBrowsec(); return; }
        managingExtensions = storeImportBusy = true;
        ShowStoreImportResult("Downloading and verifying the signed extension…");
        try
        {
            var name = await InstallStorePackage(id);
            if (!closing) ShowStoreImportResult(name is null ? "Installation canceled." : name + " is installed. Open Manage extensions for its controls.");
        }
        catch (Exception ex) when (IsStoreException(ex))
        {
            if (!closing) ShowStoreImportResult(StoreError(ex));
        }
        finally
        {
            managingExtensions = storeImportBusy = false;
            if (!closing) ScheduleChromeState();
        }
        if (!closing && id == ChromeStorePackage.ChatGptBrowserControlId && library.ExtensionFolders.ContainsKey(id))
            OpenStoreExtensionDetails(id);
    }

    private void OpenChatGptGuide() => NewTab("https://learn.chatgpt.com/docs/chrome-extension");

    private void ShowChatGptPreview()
    {
        if (isPrivate || closing) return;
        if (library.ExtensionFolders.ContainsKey(ChromeStorePackage.ChatGptBrowserControlId))
        {
            OpenStoreExtensionDetails(ChromeStorePackage.ChatGptBrowserControlId);
            return;
        }
        DisplayChromePanel("ChatGPT extension preview",
            [new("Review permissions and install", "", () => StartStoreImport(ChromeStorePackage.ChatGptBrowserControlId)),
             new("Open OpenAI’s setup guide", "", OpenChatGptGuide)], ChatGptPreviewHelp);
    }

    private void ShowStoreImportResult(string message)
    {
        storeImportStatus = message;
        status.Text = message;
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
            if (PromptInChrome("Install " + manifest.Name + "?", ExtensionPermissionSummary(manifest),
                confirmOnly: true, submitLabel: "Add to Luxi") is null)
                return null;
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

    private async void RunStoreAction(Func<Task> action)
    {
        if (managingExtensions || closing || isPrivate) return;
        managingExtensions = true;
        string previous = browsecState;
        browsecState = "busy";
        browsecStatus = "";
        ScheduleChromeState();
        try { await action(); }
        catch (Exception ex) when (IsStoreException(ex))
        {
            browsecStatus = StoreError(ex);
        }
        finally
        {
            managingExtensions = false;
            if (browsecState == "busy") browsecState = previous;
            if (!closing) ScheduleChromeState();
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
