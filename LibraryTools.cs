using System.Windows;

namespace Luxi;

public partial class BrowserWindow
{
    private void SaveLink(Link link, bool reading)
    {
        if (isPrivate || closing) return;
        var links = reading ? library.Reading : library.Bookmarks;
        if (links.All(item => item.Url != link.Url)) links.Add(link);
        if (reading) library.ReadingRead.Remove(link.Url);
        status.Text = (reading ? "Saved to reading list · " : "Bookmarked · ") + link.Title;
        Changed();
        ScheduleChromeState();
    }

    private void ShowSavedLinks(bool reading, bool unreadOnly = false)
    {
        if (closing) return;
        string title = reading ? "Reading list" : "Bookmarks";
        if (isPrivate)
        {
            ShowActions(title, [], "Open a regular window to use your saved pages.");
            return;
        }
        var links = reading ? library.Reading : library.Bookmarks;
        var rows = new List<ActionRow>();
        if (reading)
        {
            if (focused is { Data.Url.Length: > 0 })
                rows.Add(new("Save current page", "", SaveReading));
            int unread = links.Count(link => !library.ReadingRead.Contains(link.Url));
            if (links.Count > 0)
                rows.Add(new(unreadOnly ? "Show all" : "Show unread", (unreadOnly ? links.Count : unread).ToString(),
                    () => ShowSavedLinks(true, !unreadOnly)));
        }
        else rows.Add(new("Add shortcut", "", AddShortcut));
        if (htmlChrome) rows.Add(new("Organize saved pages", "Tags and bulk actions", () => OpenLibraryPlus(reading)));

        int firstLink = rows.Count;
        foreach (var link in links)
        {
            bool unread = reading && !library.ReadingRead.Contains(link.Url);
            if (unreadOnly && !unread) continue;
            rows.Add(new(unread ? "• " + link.Title : link.Title, link.Url,
                () => OpenSavedLink(link, reading), () => ShowSavedLinkOptions(link, reading, unreadOnly)));
        }
        // The fallback list has a single action per row.
        if (!htmlChrome && rows.Count > firstLink)
        {
            var options = rows.Skip(firstLink)
                .Select(row => new ActionRow(row.Title, row.Detail, row.Options!)).ToArray();
            string manage = reading ? "Manage reading list" : "Manage bookmarks";
            rows.Insert(firstLink, new(manage, "", () => ShowActions(manage, options)));
        }
        string? empty = links.Count == 0 ? (reading ? "No saved pages yet." : "No bookmarks yet.")
            : unreadOnly && rows.Count == firstLink ? "All caught up." : null;
        ShowActions(title, rows, empty);
    }

    private void OpenSavedLink(Link link, bool reading, bool split = false)
    {
        if (reading && library.ReadingRead.Add(link.Url)) Changed();
        if (split) OpenComparison(NewTab(link.Url, foreground: false));
        else NewTab(link.Url);
    }

    private void ShowSavedLinkOptions(Link link, bool reading, bool unreadOnly)
    {
        if (isPrivate || closing) return;
        var links = reading ? library.Reading : library.Bookmarks;
        void Back() => ShowSavedLinks(reading, unreadOnly);
        var rows = new List<ActionRow>
        {
            new(reading ? "Back to reading list" : "Back to bookmarks", "", Back),
            new(link.Title, link.Url, () => OpenSavedLink(link, reading)),
            new("Open in background", "", () =>
            {
                // Background tabs load lazily, so queuing an article leaves it unread.
                var tab = NewTab(link.Url, foreground: false);
                tab.Data.Title = link.Title;
                RefreshTabs();
                Back();
            }),
            new("Open in Split View", "", () => OpenSavedLink(link, reading, split: true))
        };
        if (reading)
        {
            bool read = library.ReadingRead.Contains(link.Url);
            rows.Add(new(read ? "Mark as unread" : "Mark as read", "", () =>
            {
                if (read) library.ReadingRead.Remove(link.Url);
                else library.ReadingRead.Add(link.Url);
                Changed();
                Back();
            }));
        }
        else if (links.IndexOf(link) > 0)
            rows.Add(new("Move to top", "Speed Dial", () => { MoveDial(link, -links.IndexOf(link)); Back(); }));
        var destination = reading ? library.Bookmarks : library.Reading;
        if (destination.All(item => item.Url != link.Url))
            rows.Add(new(reading ? "Add bookmark" : "Save to reading list", "", () => { SaveLink(link, !reading); Back(); }));
        rows.Add(new("Rename", "", () =>
        {
            string? name = Prompt(reading ? "Rename saved page" : "Rename bookmark", "Name", link.Title);
            int index = links.IndexOf(link);
            if (!closing && !string.IsNullOrWhiteSpace(name) && name != link.Title && index >= 0)
            {
                links[index] = link with { Title = name };
                Changed();
                if (!reading) UpdateHost();
            }
            Back();
        }));
        rows.Add(new(reading ? "Remove from reading list" : "Remove bookmark", "", () =>
        {
            string question = reading ? "Remove from reading list?" : "Remove bookmark?";
            bool remove = htmlChrome
                ? PromptInChrome(question, link.Title, confirmOnly: true, submitLabel: "Remove") is not null
                : LuxiDialog(this, link.Title, question, "Remove");
            if (!closing && remove && links.Remove(link))
            {
                if (reading) library.ReadingRead.Remove(link.Url);
                else UpdateHost();
                Changed();
            }
            Back();
        }));
        ShowActions(reading ? "Saved page" : "Bookmark", rows);
    }
}
