using System.Runtime.InteropServices;
using System.Windows;

namespace Luxi;

public partial class BrowserWindow
{
    private static readonly HashSet<string> TrackingKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id",
        "utm_source_platform", "utm_creative_format", "utm_marketing_tactic",
        "gclid", "dclid", "fbclid", "msclkid", "gbraid", "wbraid", "ttclid", "twclid",
        "mc_cid", "mc_eid"
    };

    private static string CleanPageLink(string url)
    {
        int start = url.IndexOf('?');
        int end = url.IndexOf('#');
        if (start < 0 || (end >= 0 && start > end)) return url;
        if (end < 0) end = url.Length;
        // Keep bytes, ordering, duplicate parameters and fragment intact.
        var parts = url[(start + 1)..end].Split('&');
        var kept = parts.Where(part => !TrackingKeys.Contains(Uri.UnescapeDataString(part.Split('=', 2)[0]))).ToArray();
        if (parts.Length == kept.Length) return url;
        return url[..start] + (kept.Length == 0 ? "" : "?" + string.Join('&', kept)) + url[end..];
    }

    private void CopyCleanLink() => CopyPageLink(markdown: false);
    private void CopyMarkdownLink() => CopyPageLink(markdown: true);

    private void CopyPageLink(bool markdown)
    {
        if (focused?.Data is not { } page || !Uri.TryCreate(page.Url, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0)
        {
            status.Text = "Choose a web page without embedded credentials.";
            return;
        }
        var result = CleanPageLink(uri.AbsoluteUri);
        if (markdown)
        {
            var title = string.IsNullOrWhiteSpace(page.Title) ? uri.Host : page.Title;
            var label = title.ReplaceLineEndings(" ").Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]")
                .Replace("<", "\\<").Replace(">", "\\>").Replace("*", "\\*").Replace("_", "\\_").Replace("`", "\\`");
            result = $"[{label}](<{result}>)";
        }
        try
        {
            Clipboard.SetText(result);
            status.Text = markdown ? "Markdown link copied" : "Clean link copied";
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException)
        {
            status.Text = "Clipboard unavailable. Try copying again.";
        }
    }
}
