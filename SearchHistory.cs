using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Luxi;

public partial class BrowserWindow
{
    private static long searchHistoryGeneration;
    private static long browsingHistoryGeneration;

    private bool IsSearchHistoryEntry(Link link) => link.IsSearch || IsSearchResult(link.Url);

    private bool IsSearchResult(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return false;
        if (SearchShortcuts.Any(shortcut => address.StartsWith(shortcut.Prefix, StringComparison.OrdinalIgnoreCase)))
            return true;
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

    private void ClearSearchHistory() => ClearHistory(searchOnly: true);

    private async void ClearHistory(bool searchOnly)
    {
        if (isPrivate || !ConfirmHistoryDeletion(
            searchOnly ? "Clear search history?" : "Clear browsing history?",
            searchOnly ? "Remove searches from History, Recently closed and address suggestions?"
                : "Clear visits, searches and recently closed tabs? Bookmarks, downloads, cookies and saved sign-ins are kept.")) return;
        searchHistoryGeneration++;
        ForgetClosedTabs(searchOnly);
        if (searchOnly) library.History.RemoveAll(IsSearchHistoryEntry);
        else
        {
            browsingHistoryGeneration++;
            library.History.Clear();
        }
        suggestions.IsOpen = false;
        SendChrome(new { type = "history-cleared" });
        string result;
        try
        {
            await writes.WaitAsync();
            try
            {
                string json = JsonSerializer.Serialize(library, BrowserStore.Json);
                await BrowserStore.Write("library.json", json, keepBackup: false);
            }
            finally { writes.Release(); }
            if (!searchOnly)
            {
                if (CurrentCore() is { } core)
                    await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.BrowsingHistory);
                else if (!closing)
                    await WithExtensionProfile(async profile =>
                    {
                        await profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.BrowsingHistory);
                        return true;
                    });
            }
            result = searchOnly ? "Search history cleared." : "Browsing history cleared.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or COMException)
        {
            result = "Luxi could not finish clearing history. " + ex.Message;
        }
        if (!closing)
        {
            status.Text = result;
            ShowLibrary("History", result);
        }
    }
}
