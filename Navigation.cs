using Microsoft.Web.WebView2.Core;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private BrowserTab? findOwner;
    private CoreWebView2Find? finder;
    private int findVersion;

    private void ToggleAudio(BrowserTab tab)
    {
        if (tab.View?.CoreWebView2 is { } core) core.IsMuted = !core.IsMuted;
        else if (tab.Data.Muted) { tab.Data.Muted = false; Changed(); ScheduleChromeState(); }
    }

    private void ReloadOrStop()
    {
        if (focused?.Loading == true) CurrentCore()?.Stop();
        else ReloadPage();
    }

    private void ReloadPage()
    {
        if (focused?.AccountView?.CoreWebView2 is { } account) account.Reload();
        else if (focused is { Failed: true } or { HeldUnloaded: true }) SelectTab(focused);
        else CurrentCore()?.Reload();
    }

    private void FindInPage()
    {
        if (CurrentCore() is not { } core || !chromeReady || siteAnswer != null) return;
        try
        {
            if (findOwner != focused || finder == null)
            {
                CloseFind();
                finder = core.Find;
                findOwner = focused;
                finder.ActiveMatchIndexChanged += ReportMatches;
                finder.MatchCountChanged += ReportMatches;
            }
            chromeView?.Focus();
            SendChrome(new { type = "find-show" });
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or NotImplementedException)
        { CloseFind(); status.Text = "Find is unavailable for this page."; }
    }

    private void ReportMatches(object? sender, object args)
    {
        if (finder == null || closing || findOwner != focused) return;
        try
        {
            SendChrome(new { type = "find-result", index = Math.Max(0, finder.ActiveMatchIndex), count = finder.MatchCount });
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException) { CloseFind(); }
    }

    private async void UpdateFind(JsonElement data)
    {
        if (finder is not { } engine || findOwner != focused || CurrentCore() is not { } core ||
            data.GetProperty("text").GetString() is not { Length: <= 512 } term) return;
        int version = ++findVersion;
        try
        {
            engine.Stop();
            if (term.Length == 0) return;
            var options = core.Environment.CreateFindOptions();
            options.SuppressDefaultFindDialog = true;
            options.ShouldHighlightAllMatches = true;
            options.IsCaseSensitive = data.GetProperty("matchCase").GetBoolean();
            options.ShouldMatchWord = data.GetProperty("whole").GetBoolean();
            options.FindTerm = term;
            await engine.StartAsync(options);
            if (version == findVersion) ReportMatches(engine, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or NotImplementedException)
        { if (version == findVersion) CloseFind(); }
    }

    private void MoveFind(bool previous)
    {
        if (finder == null || focused != findOwner) return;
        try
        {
            if (finder.MatchCount == 0) return;
            if (previous) finder.FindPrevious(); else finder.FindNext();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException) { CloseFind(); }
    }

    private void CloseFind()
    {
        if (finder is not { } engine) return;
        ++findVersion;
        finder = null;
        findOwner = null;
        SendChrome(new { type = "find-hide" });
        try
        {
            engine.ActiveMatchIndexChanged -= ReportMatches;
            engine.MatchCountChanged -= ReportMatches;
            engine.Stop();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException) { }
    }
}
