using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Luxi;

public partial class BrowserWindow
{
    private const string CredentialSettingsFile = "credential-settings.json";
    private const string CredentialsTitle = "Passwords and passkeys";
    private static readonly Lazy<CredentialSettings> credentialSettings = new(() =>
        BrowserStore.Read<CredentialSettings>(CredentialSettingsFile));
    private static bool changingCredentials;

    private sealed class CredentialSettings
    {
        public bool OfferToSavePasswords { get; set; } = true;
    }

    private void ConfigurePasswords(CoreWebView2 core)
    {
        core.Settings.IsPasswordAutosaveEnabled = !isPrivate && credentialSettings.Value.OfferToSavePasswords;
        if (isPrivate) core.Settings.IsGeneralAutofillEnabled = false;
    }

    private void ShowCredentials() => ShowCredentials(null);

    private void ShowCredentials(string? result)
    {
        if (isPrivate || closing) return;
        bool enabled = credentialSettings.Value.OfferToSavePasswords;
        var rows = new ActionRow[]
        {
            new("Open Luxi vault", "View and save logins with your PIN", ShowAccounts),
            new(enabled ? "Turn off password saving" : "Offer to save passwords", enabled ? "On" : "Off",
                () => ChangePasswordSaving(!enabled)),
            new("Delete autofill passwords", "WebView2 only · Luxi vault stays intact", DeleteSavedPasswords),
            new("Manage Windows passkeys", "Windows Hello and passkey providers", OpenPasskeySettings)
        };
        const string intro = "The PIN protects entries added to Luxi vault. Browser autofill and Windows passkeys are separate and cannot be displayed in the vault.";
        string help = result is null ? intro : result + " " + intro;
        if (htmlChrome) DisplayChromePanel(CredentialsTitle, rows, help);
        else ShowActions(CredentialsTitle, rows, help);
    }

    private void ChangePasswordSaving(bool enable) => RunCredentialAction(async profile =>
    {
        var config = new CredentialSettings { OfferToSavePasswords = enable };
        bool previous = profile.IsPasswordAutosaveEnabled;
        profile.IsPasswordAutosaveEnabled = enable;
        try
        {
            await BrowserStore.Write(CredentialSettingsFile, JsonSerializer.Serialize(config, BrowserStore.Json));
            credentialSettings.Value.OfferToSavePasswords = enable;
            profile.IsPasswordAutosaveEnabled = enable;
        }
        catch
        {
            profile.IsPasswordAutosaveEnabled = previous;
            throw;
        }
        return enable ? "Password saving is on." : "Password saving is off. Previously saved passwords can still autofill.";
    });

    private void DeleteSavedPasswords()
    {
        if (changingCredentials || isPrivate || !ConfirmHistoryDeletion("Delete saved passwords?",
            "Delete all browser autofill passwords? Vault entries and passkeys will stay intact.")) return;
        RunCredentialAction(async profile =>
        {
            await profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave);
            return "Saved passwords deleted.";
        });
    }

    private async void RunCredentialAction(Func<CoreWebView2Profile, Task<string>> action)
    {
        if (changingCredentials || isPrivate || closing) return;
        changingCredentials = true;
        try
        {
            string result = (CurrentCore() ?? warmPage?.CoreWebView2) is { } core
                ? await action(core.Profile) : await WithExtensionProfile(action);
            if (!closing) ShowCredentials(result);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or COMException)
        {
            if (!closing) ShowCredentials("Luxi could not change the password setting. " + ex.Message);
        }
        finally { changingCredentials = false; }
    }

    private void OpenPasskeySettings()
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:savedpasskeys") { UseShellExecute = true });
                return;
            }
            catch (Win32Exception) { }
        }
        NewTab("https://learn.microsoft.com/en-us/windows/security/identity-protection/passkeys/");
    }
}
