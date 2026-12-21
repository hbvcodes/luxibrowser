using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    // Tags are local and keyed by exact URL so copies in both lists stay together.
    private void PruneSavedTags()
    {
        library.SavedTags ??= [];
        if (library.SavedTags.Count == 0) return;
        var urls = library.Bookmarks.Concat(library.Reading).Select(link => link.Url).ToHashSet();
        foreach (var url in library.SavedTags.Keys.Where(url => !urls.Contains(url)).ToArray())
            library.SavedTags.Remove(url);
    }

    private void OpenLibraryPlus(bool reading = false)
    {
        if (isPrivate || closing || !htmlChrome) return;
        ShowDockTool("library-plus", new { reading, items = SavedPages() });
    }

    private object SavedPages()
    {
        PruneSavedTags();
        var marked = library.Bookmarks.Select(b => b.Url).ToHashSet();
        var queue = library.Reading.Select(b => b.Url).ToHashSet();
        return library.Bookmarks.Concat(library.Reading).DistinctBy(b => b.Url).Select(b => new
        {
            title = b.Title, url = b.Url, bookmark = marked.Contains(b.Url),
            reading = queue.Contains(b.Url), read = library.ReadingRead.Contains(b.Url),
            tags = library.SavedTags.GetValueOrDefault(b.Url) ?? []
        }).ToArray();
    }

    private bool HandleLibraryPlusCommand(string? command, JsonElement value)
    {
        if (command != "library-plus") return false;
        if (isPrivate || closing || value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("urls", out var ids) || ids.ValueKind != JsonValueKind.Array ||
            !value.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.String) return true;

        var requested = ids.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString()).ToHashSet();
        var selected = library.Bookmarks.Concat(library.Reading).Where(link => requested.Contains(link.Url))
            .DistinctBy(link => link.Url).ToList();
        int count = 0;
        string? notice = null;
        string? op = action.GetString();
        switch (op)
        {
            case "tag":
            case "untag":
                if (!value.TryGetProperty("tag", out var raw) || raw.ValueKind != JsonValueKind.String ||
                    raw.GetString()?.Trim() is not { Length: > 0 and <= 32 } tag || tag.Any(char.IsControl)) return true;
                var comparer = StringComparer.OrdinalIgnoreCase;
                tag = library.SavedTags.Values.SelectMany(t => t).FirstOrDefault(t => comparer.Equals(tag,t)) ?? tag;
                foreach (var link in selected)
                {
                    var labels = library.SavedTags.GetValueOrDefault(link.Url) ?? [];
                    if (op == "tag")
                    {
                        if (labels.Contains(tag, comparer)) continue;
                        if (labels.Count >= 20) { notice = "Skipped pages at the 20-tag limit."; continue; }
                        labels.Add(tag);
                        library.SavedTags[link.Url] = labels;
                    }
                    else
                    {
                        if (labels.RemoveAll(t => comparer.Equals(t, tag)) == 0) continue;
                        if (labels.Count == 0) library.SavedTags.Remove(link.Url);
                    }
                    count++;
                }
                break;
            case "bookmark":
            case "reading":
                var list = op == "bookmark" ? library.Bookmarks : library.Reading;
                var existing = list.Select(b => b.Url).ToHashSet();
                foreach (var link in selected.Where(b => !existing.Contains(b.Url)))
                {
                    list.Add(link);
                    if (op == "reading") library.ReadingRead.Remove(link.Url);
                    count++;
                }
                break;
            case "read":
            case "unread":
                foreach (var link in library.Reading.Where(b => requested.Contains(b.Url)))
                    if (op == "read" ? library.ReadingRead.Add(link.Url) : library.ReadingRead.Remove(link.Url)) count++;
                break;
            case "open":
            case "split":
                if (selected.Count != 1) return true;
                bool reading = value.TryGetProperty("reading", out var source) && source.ValueKind == JsonValueKind.True &&
                    library.Reading.Any(b => b.Url == selected[0].Url);
                CloseChromePanel();
                OpenSavedLink(selected[0], reading, split: op == "split");
                return true;
            default: return true;
        }
        if (count > 0) { Changed(); ScheduleChromeState(); }
        notice ??= count switch { 0 => "No changes needed.", 1 => "Updated one page.", _ => $"Updated {count} pages." };
        SendChrome(new { type = "library-plus-data", items = SavedPages(), notice });
        return true;
    }
}
