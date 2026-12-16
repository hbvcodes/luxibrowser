using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Luxi;

public partial class BrowserWindow
{
    private void DuplicateTab(BrowserTab source)
    {
        int index = tabs.IndexOf(source);
        if (index < 0) return;
        var record = Clone(source.Data);
        record.Pinned = false;
        record.KeepRunning = false;
        var duplicate = new BrowserTab(record);
        tabs.Insert(index + 1, duplicate);
        SelectTab(duplicate);
    }

    private void CopyTabLink(BrowserTab tab)
    {
        if (!tabs.Contains(tab)) return;
        try
        {
            Clipboard.SetText(tab.Data.Url.Length == 0 ? "luxi://speed-dial" : tab.Data.Url);
            status.Text = "Tab link copied";
        }
        catch (COMException) { status.Text = "Clipboard unavailable. Try copying again."; }
    }

    private void MoveToEdge(BrowserTab tab, bool first)
    {
        if (!tabs.Contains(tab)) return;
        var peers = tabs.Where(t => t.Data.Workspace == tab.Data.Workspace && t.Data.Pinned == tab.Data.Pinned);
        var edge = first ? peers.First() : peers.Last();
        if (tab == edge) return;
        tabs.Remove(tab);
        tabs.Insert(tabs.IndexOf(edge) + (first ? 0 : 1), tab);
        RefreshTabs();
        Changed();
    }

    private enum CloseRange { Others, Before, After, Duplicates }

    private MenuItem CloseMultipleMenu(BrowserTab anchor)
    {
        var menu = new MenuItem { Header = "Close multiple tabs" };
        bool vertical = preferences.VerticalTabs;
        menu.Items.Add(Item("Other tabs", () => CloseMultipleTabs(anchor, CloseRange.Others)));
        menu.Items.Add(Item(vertical ? "Tabs above" : "Tabs to the left", () => CloseMultipleTabs(anchor, CloseRange.Before)));
        menu.Items.Add(Item(vertical ? "Tabs below" : "Tabs to the right", () => CloseMultipleTabs(anchor, CloseRange.After)));
        menu.Items.Add(Item("Duplicates of this tab", () => CloseMultipleTabs(anchor, CloseRange.Duplicates)));
        menu.IsEnabled = tabs.Any(t => t != anchor && t.Data.Workspace == anchor.Data.Workspace);
        return menu;
    }

    private void CloseMultipleTabs(BrowserTab anchor, CloseRange range)
    {
        IEnumerable<BrowserTab> Candidates()
        {
            int index = tabs.IndexOf(anchor);
            if (index < 0 || anchor.Data.Workspace != workspace) yield break;
            for (int i = 0; i < tabs.Count; i++)
            {
                var tab = tabs[i];
                if (tab == anchor || tab.Data.Workspace != workspace || tab.Data.Pinned ||
                    range == CloseRange.Before && i >= index ||
                    range == CloseRange.After && i <= index ||
                    range == CloseRange.Duplicates && tab.Data.Url != anchor.Data.Url) continue;
                if (!IsProtected(tab) && !HasActivity(tab)) yield return tab;
            }
        }

        var requested = Candidates().ToDictionary(t => t, t => t.Data.Url);
        if (requested.Count == 0)
        {
            status.Text = "No matching unprotected tabs to close";
            return;
        }
        string title = requested.Count == 1 ? "Close 1 tab?" : $"Close {requested.Count} tabs?";
        const string warning = "Unsaved changes may be lost. Pinned and protected tabs, audio and downloads stay open.";
        bool confirmed = htmlChrome
            ? PromptInChrome(title, warning, confirmOnly: true, submitLabel: "Close") is not null
            : MessageBox.Show(this, warning, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        if (!confirmed || closing) return;

        // A page may navigate, start a download or open a tab while the confirmation is visible.
        var targets = Candidates().Where(t => requested.TryGetValue(t, out string? url) && url == t.Data.Url)
            .OrderBy(t => t == active).ToArray();
        if (active is not null && targets.Contains(active)) SelectTab(anchor);
        foreach (var tab in targets) CloseTab(tab);
    }

    private void ShowRecentlyClosed()
    {
        const string title = "Recently closed tabs";
        if (htmlChrome && closedTabs.Count == 0)
        {
            DisplayChromePanel(title, [], empty: "No tabs closed in this window yet.");
            return;
        }
        ShowActions(title, closedTabs.Take(100).Select(record => new ActionRow(record.Title,
            record.Workspace + " · " + (record.Url.Length == 0 ? "luxi://speed-dial" : record.Url), () =>
            {
                if (!closedTabs.Contains(record)) return;
                RemoveClosedTabs(t => t == record);
                closedTabs.Push(record);
                ReopenTab();
            })));
    }

    private void ForgetClosedTabs(bool searchOnly)
    {
        if (searchOnly) RemoveClosedTabs(t => IsSearchResult(t.Url));
        else closedTabs.Clear();
    }

    private void RemoveClosedTabs(Func<TabRecord, bool> remove)
    {
        // Stack enumeration is newest first. Rebuild oldest first so Ctrl+Shift+T keeps its order.
        var keep = closedTabs.Where(t => !remove(t)).Reverse().ToArray();
        closedTabs.Clear();
        foreach (var record in keep) closedTabs.Push(record);
    }
}
