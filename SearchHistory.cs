using System.Windows;

namespace Luxi;

public partial class BrowserWindow
{
    private static long searchHistoryGeneration;

    private bool IsSearchHistoryEntry(Link link) => link.IsSearch || IsSearchResult(link.Url);

    private bool IsSearchResult(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return false;
        string host = uri.IdnHost;
        if (((host is "www.google.com" or "google.com" or "www.google.co.uk" or "google.co.uk" or "www.bing.com" or "bing.com")
             && uri.AbsolutePath == "/search") ||
            ((host is "duckduckgo.com" or "www.duckduckgo.com") && uri.AbsolutePath == "/"))
        {
            if (uri.Query.TrimStart('?').Split('&').Any(part => part.StartsWith("q=", StringComparison.Ordinal) && part.Length > 2))
                return true;
        }

        const string marker = "luxi-search-term-placeholder";
        string template = preferences.SearchUrl;
        if (!template.Contains("{query}", StringComparison.Ordinal) ||
            !Uri.TryCreate(template.Replace("{query}", marker, StringComparison.Ordinal), UriKind.Absolute, out var search))
            return false;
        string[] parts = search.AbsoluteUri.Split(marker, 2, StringSplitOptions.None);
        string url = uri.AbsoluteUri;
        return parts.Length == 2 && url.Length > parts[0].Length + parts[1].Length &&
            url.StartsWith(parts[0], StringComparison.Ordinal) && url.EndsWith(parts[1], StringComparison.Ordinal);
    }

    private bool ConfirmHistoryDeletion(string title, string message) => htmlChrome
        ? PromptInChrome(title, message, confirmOnly: true) is not null
        : MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void ClearSearchHistory()
    {
        if (isPrivate || !ConfirmHistoryDeletion("Clear search history?",
            "Remove searches from Luxi’s History and address bar suggestions?")) return;
        searchHistoryGeneration++;
        library.History.RemoveAll(IsSearchHistoryEntry);
        suggestions.IsOpen = false;
        SendChrome(new { type = "dismiss-menus" });
        ShowLibrary("History");
        await Save(redactLibraryBackup: true);
    }
}
