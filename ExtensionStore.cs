using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private const string ExtensionStoreUrl = "luxi://extensions";
    private static bool installingBrowsec;
    private string browsecState = "available";
    private string browsecStatus = "";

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
            (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(extension => extension.Id == BrowsecPackage.Id)?.IsEnabled));
    });

    private void UseBrowsec() => RunStoreAction(async () =>
    {
        bool installed = await WithExtensionProfile(async profile =>
        {
            var extension = (await profile.GetBrowserExtensionsAsync()).FirstOrDefault(item => item.Id == BrowsecPackage.Id);
            if (extension is null) return false;
            if (!extension.IsEnabled) await extension.EnableAsync(true);
            return true;
        });

        if (!installed)
        {
            if (installingBrowsec)
                throw new InvalidOperationException("Browsec is already being installed in another Luxi window.");
            installingBrowsec = true;
            try
            {
                if (PromptInChrome("Install Browsec VPN?",
                    "Browsec can read and change data on websites you visit and control how Luxi routes browsing traffic.",
                    confirmOnly: true) is null) return;
                await InstallBrowsec();
            }
            finally { installingBrowsec = false; }
        }

        SetBrowsecState(true);
        string? popup = library.ExtensionFolders.TryGetValue(BrowsecPackage.Id, out string? folder)
            ? ReadExtensionManifest(folder).PopupPage : "popup/popup.html";
        if (popup is null) throw new InvalidOperationException("Browsec does not declare a controls page.");
        await OpenExtensionControls(BrowsecPackage.Id, "Browsec VPN", popup);
    });

    private async Task InstallBrowsec()
    {
        browsecStatus = "Downloading and verifying Browsec from the Chrome Web Store…";
        ScheduleChromeState();
        string folder = Path.Combine(ImportRoot, Guid.NewGuid().ToString("N"));
        bool registered = false;
        try
        {
            var shared = await GetEnvironment();
            await BrowsecPackage.DownloadAndExtract(shared.BrowserVersionString, folder);
            ObjectDisposedException.ThrowIf(closing, this);
            await WithExtensionProfile(async profile =>
            {
                var extension = await profile.AddBrowserExtensionAsync(folder);
                if (extension.Id != BrowsecPackage.Id)
                {
                    await extension.RemoveAsync();
                    throw new InvalidDataException("Browsec registered with an unexpected extension ID.");
                }
                registered = true;
                return true;
            });
            library.ExtensionFolders.TryGetValue(BrowsecPackage.Id, out string? previous);
            library.ExtensionFolders[BrowsecPackage.Id] = folder;
            Changed();
            DeleteImport(previous);
        }
        finally
        {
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
            or ArgumentException or COMException or HttpRequestException or OperationCanceledException or CryptographicException)
        {
            browsecStatus = ex is HttpRequestException or OperationCanceledException
                ? "Could not download Browsec from the Chrome Web Store. Try again." : ex.Message;
        }
        finally
        {
            managingExtensions = false;
            if (browsecState == "busy") browsecState = previous;
            if (!closing) ScheduleChromeState();
        }
    }
}
