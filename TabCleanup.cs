using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private sealed record CleanupUndo(WeakReference<TabRecord> Record, int Index, string Source, string? Destination);
    private readonly List<CleanupUndo> cleanupUndo = [];
    private Dictionary<Guid, (string Url,string Space)> cleanupReview = [];
    private Guid cleanupToken;

    private bool CanClean(BrowserTab t) => IsWebUrl(t.Data.Url) && t.LocalDocument == null &&
        !t.Data.Pinned && !t.Playing && t != requestingTab && Eligible(t);

    private void ShowTabCleanup() => ReviewTabs("");

    private void ReviewTabs(string message)
    {
        if (closing || !chromeReady || promptFrame != null || siteAnswer != null || AtlasOpen || CaptureActive) return;
        cleanupToken = Guid.NewGuid();
        var pages = tabs.Where(t => IsWebUrl(t.Data.Url) && t.LocalDocument == null).ToList();
        var eligible = pages.Where(CanClean).ToHashSet();
        cleanupReview = eligible.ToDictionary(t => t.InstanceId, t => (t.Data.Url,t.Data.Workspace));
        // Keep at least one copy in each workspace and group. Exact addresses include query and fragment.
        var extras = pages.GroupBy(t => (t.Data.Workspace,t.Data.Group,t.Data.Url))
            .SelectMany(g => g.OrderBy(t => eligible.Contains(t)).ThenByDescending(t => t.LastActive).Skip(1))
            .ToHashSet();
        var now = DateTime.UtcNow;
        ShowDockTool("cleanup", new {
            token = cleanupToken, message, undo = cleanupUndo.Count > 0,
            workspaces, workspace, protectedCount = pages.Count - eligible.Count,
            items = eligible.OrderByDescending(extras.Contains).ThenBy(t => t.LastActive).Select(t => new {
                id = t.InstanceId, title = t.Data.Title == t.Data.Url ? "" : t.Data.Title,
                address = AtlasAddress(t.Data.Url), space = t.Data.Workspace, group = t.Data.Group,
                minutes = Math.Max(0,(int)(now-t.LastActive).TotalMinutes),
                duplicate = extras.Contains(t), sleeping = t.State is ViewState.Unloaded or ViewState.Suspended
            }).ToArray()
        });
    }

    private bool HandleCleanupCommand(string? command, JsonElement value)
    {
        if (command == "tab-cleanup") { ShowTabCleanup(); return true; }
        if (command is not ("cleanup-close" or "cleanup-move" or "cleanup-undo" or "cleanup-end")) return false;
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("token",out var token) ||
            token.ValueKind != JsonValueKind.String || !token.TryGetGuid(out var key) || key != cleanupToken || key == Guid.Empty) return true;
        if (command == "cleanup-end") { cleanupToken = Guid.Empty; cleanupReview.Clear(); return true; }
        if (closing || promptFrame != null || siteAnswer != null) return true;
        if (command == "cleanup-undo") { UndoTabCleanup(); return true; }
        if (!value.TryGetProperty("ids",out var ids) || ids.ValueKind != JsonValueKind.Array) return true;
        var selected = new HashSet<Guid>();
        foreach (var item in ids.EnumerateArray())
            if (item.ValueKind != JsonValueKind.String || !item.TryGetGuid(out var id) || !cleanupReview.ContainsKey(id) || !selected.Add(id)) return true;
        if (selected.Count == 0) return true;
        string? destination = null;
        if (command == "cleanup-move")
        {
            if (!value.TryGetProperty("space",out var space) || space.ValueKind != JsonValueKind.String ||
                !workspaces.Contains(destination = space.GetString()!)) return true;
        }
        else if (PromptInChrome($"Close {selected.Count} selected?", "Unsaved changes may be lost. Undo restores pages, not form input.", confirmOnly:true, submitLabel:"Close tabs") == null) return true;
        if (closing || cleanupToken != key) return true;
        var chosen = tabs.Select((tab,index)=>(tab,index)).Where(x=>selected.Contains(x.tab.InstanceId)).ToList();
        if (value.TryGetProperty("filter",out var filter) && filter.ValueKind==JsonValueKind.String && filter.GetString()=="duplicates")
        {
            var kept = tabs.Where(t=>!selected.Contains(t.InstanceId) && t.LocalDocument==null)
                .Select(t=>(t.Data.Workspace,t.Data.Group,t.Data.Url)).ToHashSet();
            if (chosen.Any(x=>!kept.Contains((x.tab.Data.Workspace,x.tab.Data.Group,x.tab.Data.Url))))
            {
                ReviewTabs("An original tab changed. Review the refreshed list before removing duplicates.");
                return true;
            }
        }
        if (chosen.Count != selected.Count || chosen.Any(x=>!CanClean(x.tab) ||
            cleanupReview[x.tab.InstanceId] != (x.tab.Data.Url,x.tab.Data.Workspace)))
        {
            ReviewTabs("Tabs changed. Nothing was modified. Review the refreshed list.");
            return true;
        }
        chosen.RemoveAll(x=>x.tab.Data.Workspace == destination);
        if (chosen.Count == 0) return true;
        cleanupUndo.Clear();
        foreach (var (tab,index) in chosen)
        {
            cleanupUndo.Add(new(new(tab.Data),index,tab.Data.Workspace,destination));
            if (destination != null) tab.Data.Workspace = destination;
            else CloseTab(tab);
        }
        RefreshTabs();
        Changed();
        ReviewTabs((destination == null ? "Closed " : "Moved ") + chosen.Count + (chosen.Count == 1 ? " tab." : " tabs."));
        return true;
    }

    private void UndoTabCleanup()
    {
        int restored = 0;
        foreach (var action in cleanupUndo)
        {
            if (!action.Record.TryGetTarget(out var record)) continue;
            if (action.Destination == null)
            {
                if (!closedTabs.Contains(record) || !workspaces.Contains(record.Workspace)) continue;
                RemoveClosedTabs(t => t == record);
                tabs.Insert(Math.Min(action.Index,tabs.Count),new BrowserTab(record));
            }
            else
            {
                var tab = tabs.FirstOrDefault(t => t.Data == record);
                if (tab == null || IsForeground(tab) || !workspaces.Contains(action.Source) ||
                    record.Workspace != action.Destination) continue;
                record.Workspace = action.Source;
            }
            restored++;
        }
        cleanupUndo.Clear();
        if (restored > 0) { RefreshTabs(); Changed(); }
        ReviewTabs(restored == 0 ? "No changes left to undo." : $"Restored {restored} " + (restored == 1 ? "tab." : "tabs."));
    }
}
