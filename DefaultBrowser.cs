using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace Luxi;

internal static class DefaultBrowser
{
    private const string Client = @"Software\Clients\StartMenuInternet\LuxiBrowser";
    private const string Capabilities = Client + @"\Capabilities";
    private const string Registered = @"Software\RegisteredApplications";
    private const string ProgId = @"Software\Classes\LuxiBrowserHTML";

    internal static IEnumerable<(string Path, string Name, string Value)> Registration(string executable)
    {
        string command = $"\"{executable}\" \"%1\"";
        string icon = $"\"{executable}\",0";
        yield return (Client, "", "Luxi Browser");
        yield return (Client + @"\DefaultIcon", "", icon);
        yield return (Client + @"\shell\open\command", "", $"\"{executable}\"");
        yield return (Capabilities, "ApplicationName", "Luxi Browser");
        yield return (Capabilities, "ApplicationDescription", "Browse websites and open HTML documents with Luxi.");
        yield return (Capabilities, "ApplicationIcon", icon);
        yield return (Capabilities + @"\Startmenu", "StartMenuInternet", "LuxiBrowser");
        foreach (var scheme in new[] { "http", "https" })
            yield return (Capabilities + @"\URLAssociations", scheme, "LuxiBrowserHTML");
        foreach (var extension in new[] { ".html", ".htm" })
            yield return (Capabilities + @"\FileAssociations", extension, "LuxiBrowserHTML");
        yield return (ProgId, "", "Luxi HTML Document");
        yield return (ProgId, "URL Protocol", "");
        yield return (ProgId + @"\Application", "ApplicationName", "Luxi Browser");
        yield return (ProgId + @"\Application", "ApplicationIcon", icon);
        yield return (ProgId + @"\DefaultIcon", "", icon);
        yield return (ProgId + @"\shell\open\command", "", command);
        yield return (Registered, "Luxi Browser", Capabilities);
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int change, uint flags, IntPtr first, IntPtr second);

    internal static bool Register()
    {
        if (Environment.ProcessPath is not { } exe || !Path.GetFileName(exe).Equals("LuxiBrowser.exe",StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            bool changed = false;
            foreach (var (path,name,value) in Registration(exe))
            {
                using var key = Registry.CurrentUser.CreateSubKey(path);
                if (key.GetValue(name) as string == value) continue;
                key.SetValue(name,value,RegistryValueKind.String);
                changed = true;
            }
            if (changed) SHChangeNotify(0x08000000,0,IntPtr.Zero,IntPtr.Zero);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    internal static string? Target(string arg)
    {
        if (!Uri.TryCreate(arg,UriKind.Absolute,out var uri)) return null;
        if (uri.Scheme is "http" or "https") return uri.AbsoluteUri;
        if (uri.IsFile && !uri.IsUnc && string.IsNullOrEmpty(uri.Host) &&
            Path.GetExtension(uri.LocalPath).ToLowerInvariant() is ".htm" or ".html" && File.Exists(uri.LocalPath))
            return uri.AbsoluteUri;
        return null;
    }
}

public partial class BrowserWindow
{
    private void SetDefaultBrowser()
    {
        if (!DefaultBrowser.Register()) { status.Text = "Unable to register Luxi. Run Luxi setup and try again."; return; }
        try
        {
            string uri = OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)
                ? "ms-settings:defaultapps?registeredAppUser=Luxi%20Browser" : "ms-settings:defaultapps";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Win32Exception) { status.Text = "Open Windows Settings → Apps → Default apps → Luxi Browser."; }
    }
}
