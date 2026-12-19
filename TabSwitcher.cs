using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private bool switcherOpen;
    private string? switcherSnapshot;

    private void ToggleSwitcher()
    {
        if (switcherOpen) { DismissSwitcher(); return; }
        if (!chromeReady || closing || AtlasOpen || CaptureActive || receiptOpen ||
            promptFrame != null || siteAnswer != null) return;
        CloseFind();
        CloseExtensionPopup();
        CloseChromePanel();
        chromeView?.Focus();
        switcherOpen = true;
        SendChrome(new { type = "switcher-show" });
        RefreshSwitcher();
    }

    private void RefreshSwitcher()
    {
        if (!switcherOpen || closing || chromeView?.CoreWebView2 is not { } core) return;
        var snapshot = JsonSerializer.Serialize(new
        {
            type = "switcher-data",
            items = tabs.OrderBy(t => t == focused).ThenByDescending(t => t.LastActive).Select(t =>
            {
                string address = AtlasAddress(t.Data.Url);
                return new
                {
                    id = t.InstanceId, address, workspace = t.Data.Workspace, group = t.Data.Group,
                    title = t.Data.Title == t.Data.Url || string.IsNullOrWhiteSpace(t.Data.Title) ? address : t.Data.Title,
                    current = t == focused, pinned = t.Data.Pinned, downloading = t.Downloads > 0
                };
            })
        });
        if (snapshot == switcherSnapshot) return;
        switcherSnapshot = snapshot;
        core.PostWebMessageAsJson(snapshot);
    }

    private void DismissSwitcher()
    {
        switcherOpen = false;
        switcherSnapshot = null;
        SendChrome(new { type = "switcher-hide" });
    }

    private bool HandleSwitcherCommand(string? command, JsonElement value)
    {
        if (command == "tab-switcher") { ToggleSwitcher(); return true; }
        if (command is not ("switcher-dismiss" or "switcher-close" or "switcher-select")) return false;
        if (!switcherOpen) return true;
        if (command == "switcher-dismiss") { DismissSwitcher(); return true; }
        if (value.ValueKind != JsonValueKind.String || !value.TryGetGuid(out var id) ||
            tabs.FirstOrDefault(t => t.InstanceId == id) is not { } tab) return true;
        if (command == "switcher-select")
        {
            DismissSwitcher();
            SelectTab(tab);
        }
        else if (tab.Downloads == 0 && !tab.Data.Pinned)
        {
            CloseTab(tab);
            RefreshSwitcher();
        }
        return true;
    }
}
