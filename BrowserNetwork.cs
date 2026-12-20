using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private sealed class NetworkRoute { public string Proxy { get; set; } = ""; }
    private const string RouteFile = "network-route.json";
    private static readonly string CurrentRoute = ReadRoute();

    internal static string? ProxyEndpoint(string input)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("socks5" or "https" or "http") ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6) ||
            uri.UserInfo.Length != 0 || uri.PathAndQuery != "/" || uri.Fragment.Length != 0 ||
            uri.Port is < 1 or > 65535 || uri.Scheme == "http" && !uri.IsLoopback) return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static string ReadRoute()
    {
        var value = BrowserStore.Read<NetworkRoute>(RouteFile).Proxy;
        return ProxyEndpoint(value) ?? "";
    }

    private void NetworkPanel(string? note = null)
    {
        var next = ReadRoute();
        var rows = new List<ActionRow>
        {
            new("Open Windows VPN settings", "System connections", () => Process.Start(new ProcessStartInfo("ms-settings:network-vpn"){UseShellExecute=true})),
            new("Browsec for desktop", "Official download", () => NewTab("https://browsec.com/en/desktop")),
            new("Check public IP and location", "Browsec", () => NewTab("https://browsec.com/en/what-is-my-ip")),
            new("Set browser proxy", "HTTPS, SOCKS5 or local HTTP", () =>
            {
                var input = Prompt("Browser proxy","Only use an endpoint you trust. Restart Luxi to apply.",next);
                if(input == null)return;
                if(ProxyEndpoint(input.Trim()) is not { } endpoint){NetworkPanel("Use https://host:port, socks5://host:port or http://127.0.0.1:port without credentials.");return;}
                SaveRoute(endpoint);
            }),
            new("Use system routing", "Remove browser proxy", () => SaveRoute(""))
        };
        ShowActions("VPN and proxy", rows, note ?? (next != CurrentRoute ? "Restart Luxi to apply changes." :
            (CurrentRoute.Length==0 ? "Using system routing. " : "Browser proxy configured. ") +
            "Connect a VPN in its desktop app. Check your IP before relying on a connection. A browser proxy only routes website requests."));
    }
    private void SaveRoute(string value)
    {
        try { BrowserStore.WriteAtomic(RouteFile,JsonSerializer.Serialize(new NetworkRoute {Proxy=value}),false); NetworkPanel(); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){NetworkPanel("Could not save proxy settings.");}
    }
}
