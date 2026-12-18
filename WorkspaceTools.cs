namespace Luxi;

public partial class BrowserWindow
{
    private void ShowSnapshotManager()
    {
        if (isPrivate || closing) return;
        var rows = new List<ActionRow>
        {
            new("Save or restore a snapshot", "", ShowSnapshots)
        };
        foreach (var snapshot in library.Snapshots)
        {
            string count = snapshot.Tabs.Count == 1 ? "1 tab" : $"{snapshot.Tabs.Count} tabs";
            rows.Add(new(snapshot.Name, count, () => ShowSnapshotOptions(snapshot)));
        }
        ShowActions("Manage snapshots", rows, library.Snapshots.Count == 0
            ? "No snapshots saved yet." : "Select a snapshot to rename or delete it.");
    }

    private void ShowSnapshotOptions(Snapshot snapshot, string? notice = null)
    {
        if (isPrivate || closing) return;
        if (!library.Snapshots.Contains(snapshot)) { ShowSnapshotManager(); return; }
        ShowActions("Snapshot options", [
            new("Back to snapshots", "", ShowSnapshotManager),
            new("Rename snapshot", "", () =>
            {
                string? name = Prompt("Rename snapshot", "Snapshot name", snapshot.Name)?.Trim();
                if (closing) return;
                if (name is null) { ShowSnapshotOptions(snapshot); return; }
                if (name.Length is 0 or > 120)
                {
                    ShowSnapshotOptions(snapshot, "Enter a name between 1 and 120 characters.");
                    return;
                }
                if (library.Snapshots.Any(other => other != snapshot &&
                    string.Equals(name, other.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    ShowSnapshotOptions(snapshot, "That name is already in use. Choose another name.");
                    return;
                }
                int index = library.Snapshots.IndexOf(snapshot);
                if (index >= 0 && name != snapshot.Name)
                {
                    library.Snapshots[index] = snapshot with { Name = name };
                    Changed();
                }
                ShowSnapshotManager();
            }),
            new("Delete snapshot", "", () =>
            {
                if (PromptInChrome("Delete snapshot?", $"Remove “{snapshot.Name}” from saved snapshots? Your open tabs will stay open.",
                    confirmOnly: true, submitLabel: "Delete") is null)
                {
                    ShowSnapshotOptions(snapshot);
                    return;
                }
                if (library.Snapshots.Remove(snapshot)) Changed();
                ShowSnapshotManager();
            })
        ], notice ?? snapshot.Name);
    }
}
