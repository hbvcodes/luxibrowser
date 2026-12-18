using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace Luxi;

public partial class BrowserWindow
{
    private bool AtlasOpen { get; set; }
    private int atlasGeneration;
    private string? atlasLastState;
    private sealed record AtlasPreview(string Address, string Image, long Timestamp);
    private readonly Dictionary<Guid, AtlasPreview> atlasPreviews = [];
    private readonly Dictionary<Guid, object> atlasCaptures = [];
    private int atlasInFlight;

    private void ToggleAtlas()
    {
        if (AtlasOpen) { CloseAtlas(); return; }
        if (closing || !chromeReady || promptFrame is not null) return;
        CloseExtensionPopup();
        if (chromePanel is not null) CloseChromePanel();
        CacheTabPreview(active);
        CacheTabPreview(comparison);
        chromeView?.Focus();
        AtlasOpen = true;
        atlasGeneration++;
        SendChrome(new { type = "atlas-show", generation = atlasGeneration });
        RefreshAtlas();
        foreach (var tab in tabs)
            if (atlasPreviews.TryGetValue(tab.InstanceId, out var preview) && preview.Address == tab.Data.Url)
                SendAtlasPreview(tab, preview.Image);
    }

    private void CloseAtlas()
    {
        if (!AtlasOpen) return;
        AtlasOpen = false;
        atlasLastState = null;
        SendChrome(new { type = "atlas-hide", generation = atlasGeneration });
    }

    private static string AtlasAddress(string url)
    {
        if (url.Length == 0) return "luxi://speed-dial";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return url;
        // Keep credentials, query strings and fragments out of overview cards.
        return uri.IdnHost + (uri.IsDefaultPort ? "" : ":" + uri.Port) + uri.AbsolutePath.TrimEnd('/');
    }

    private void RefreshAtlas()
    {
        if (!AtlasOpen || closing || chromeView?.CoreWebView2 is not { } core) return;
        var message = JsonSerializer.Serialize(new
        {
            type = "atlas-data", generation = atlasGeneration, workspaces, workspace,
            privateWindow = isPrivate, current = focused?.InstanceId,
            tabs = tabs.Select(tab =>
            {
                string url = AtlasAddress(tab.Data.Url);
                return new
                {
                    id = tab.InstanceId, url, workspace = tab.Data.Workspace, group = tab.Data.Group,
                    title = tab.Data.Title == tab.Data.Url || string.IsNullOrWhiteSpace(tab.Data.Title) ? url : tab.Data.Title,
                    pinned = tab.Data.Pinned, split = comparison is not null && IsForeground(tab),
                    canCompare = tab.Data.Workspace == workspace && !IsForeground(tab),
                    sleeping = tab.State is ViewState.Suspended or ViewState.Unloaded && InternalPageTitle(tab.Data.Url) is null,
                    recent = new DateTimeOffset(tab.LastActive).ToUnixTimeMilliseconds()
                };
            })
        });
        if (message == atlasLastState) return;
        atlasLastState = message;
        core.PostWebMessageAsJson(message);
    }

    private bool HandleAtlasCommand(string? command, JsonElement value)
    {
        if (command == "atlas") { ToggleAtlas(); return true; }
        if (command is null || !command.StartsWith("atlas-", StringComparison.Ordinal)) return false;
        if (!AtlasOpen || value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("generation", out var gen) || !gen.TryGetInt32(out int generation) ||
            generation != atlasGeneration) return true;
        if (command == "atlas-dismiss") { CloseAtlas(); return true; }
        if (command == "atlas-move") { MoveAtlasSelection(value); return true; }
        if (!value.TryGetProperty("id", out var key) || key.ValueKind != JsonValueKind.String || !key.TryGetGuid(out Guid id) ||
            tabs.FirstOrDefault(item => item.InstanceId == id) is not { } tab) return true;
        switch (command)
        {
            case "atlas-open":
                CloseAtlas();
                SelectTab(tab);
                break;
            case "atlas-close-tab":
                CloseTab(tab);
                RefreshAtlas();
                break;
            case "atlas-compare" when tab.Data.Workspace == workspace && !IsForeground(tab):
                CloseAtlas();
                OpenComparison(tab);
                break;
        }
        return true;
    }

    private void MoveAtlasSelection(JsonElement value)
    {
        if (!value.TryGetProperty("ids", out var ids) || ids.ValueKind != JsonValueKind.Array ||
            !value.TryGetProperty("destination", out var to) || to.ValueKind != JsonValueKind.String) return;
        var requested = new HashSet<Guid>();
        foreach (var key in ids.EnumerateArray())
            if (key.ValueKind != JsonValueKind.String || !key.TryGetGuid(out Guid id) || !requested.Add(id)) return;
        var chosen = tabs.Where(t => requested.Contains(t.InstanceId)).ToList();
        if (chosen.Count == 0 || chosen.Count != requested.Count) { RefreshAtlas(); return; }
        string destination = to.GetString()!;
        if (value.TryGetProperty("create", out var create) && create.ValueKind == JsonValueKind.True)
        {
            destination = destination.Trim();
            if (destination.Length is < 1 or > 80 || destination.Any(char.IsControl) ||
                workspaces.Contains(destination, StringComparer.OrdinalIgnoreCase))
            {
                SendChrome(new { type = "atlas-invalid", generation = atlasGeneration });
                return;
            }
            workspaces.Add(destination);
        }
        else if (!workspaces.Contains(destination)) return;

        foreach (var tab in chosen) tab.Data.Workspace = destination;
        // Follow the current page. A background move must never start an unloaded tab.
        if (active is not null) workspace = active.Data.Workspace;
        if (comparison is not null && comparison.Data.Workspace != workspace)
        {
            comparison = null;
            focused = active;
            UpdateHost();
        }
        Changed();
        RefreshTabs();
        RefreshAtlas();
        SendChrome(new { type = "atlas-moved", generation = atlasGeneration, destination, count = chosen.Count });
    }

    // Previews belong to the window. Never capture a private, hidden or suspended view.
    // At most two captures run concurrently and only 20 small JPEGs are retained.
    private void CacheTabPreview(BrowserTab? tab)
    {
        if (closing || isPrivate || atlasInFlight >= 2 ||
            tab is not { State: ViewState.Live, Loading: false, View: { IsVisible: true } view } ||
            view.CoreWebView2 is not { } core || view.ActualWidth < 32 || view.ActualHeight < 32 ||
            view.ActualWidth * view.ActualHeight > 12_000_000 ||
            InternalPageTitle(tab.Data.Url) is not null || !tabs.Contains(tab)) return;
        Guid id = tab.InstanceId;
        if (atlasCaptures.ContainsKey(id) || atlasPreviews.TryGetValue(id, out var previous) &&
            previous.Address == tab.Data.Url && Environment.TickCount64 - previous.Timestamp < 2000) return;
        var request = new object();
        atlasCaptures[id] = request;
        atlasInFlight++;
        _ = CaptureAsync();

        async Task CaptureAsync()
        {
            string address = tab.Data.Url;
            bool landscape = view.ActualWidth >= view.ActualHeight;
            bool Current() => !closing && tab.View == view && tab.Data.Url == address &&
                atlasCaptures.GetValueOrDefault(id) == request && tabs.Contains(tab);
            try
            {
                using var stream = new MemoryStream();
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, stream)
                    .WaitAsync(TimeSpan.FromSeconds(6));
                if (!Current() || stream.Length is 0 or > 6_000_000) return;
                var image = await Task.Run(() => ResizeAtlasPreview(stream, landscape));
                if (!Current() || image is null) return;
                if (atlasPreviews.Count >= 20 && !atlasPreviews.ContainsKey(id))
                {
                    var oldest = atlasPreviews.MinBy(pair => pair.Value.Timestamp).Key;
                    atlasPreviews.Remove(oldest);
                    if (AtlasOpen) SendChrome(new { type = "atlas-preview", generation = atlasGeneration, id = oldest, image = "" });
                }
                atlasPreviews[id] = new AtlasPreview(address, image, Environment.TickCount64);
                if (AtlasOpen) SendAtlasPreview(tab, image);
            }
            catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or IOException or NotSupportedException or
                ArgumentException or FormatException or OperationCanceledException or System.Runtime.InteropServices.COMException)
            {
                // The page may have changed or been discarded during the capture.
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
            finally
            {
                if (atlasCaptures.GetValueOrDefault(id) == request) atlasCaptures.Remove(id);
                atlasInFlight--;
            }
        }
    }

    private static string? ResizeAtlasPreview(Stream input, bool landscape)
    {
        input.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = input;
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (landscape) image.DecodePixelWidth = 448;
        else image.DecodePixelHeight = 448;
        image.EndInit();
        if (image.PixelWidth > 512 || image.PixelHeight > 512) return null;
        var encoder = new JpegBitmapEncoder { QualityLevel = 75 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.Length <= 96_000 ? "data:image/jpeg;base64," + Convert.ToBase64String(output.ToArray()) : null;
    }

    private void SendAtlasPreview(BrowserTab tab, string image) =>
        SendChrome(new { type = "atlas-preview", generation = atlasGeneration, id = tab.InstanceId, image });

    private void ForgetTabPreview(BrowserTab tab)
    {
        atlasCaptures.Remove(tab.InstanceId);
        if (atlasPreviews.Remove(tab.InstanceId) && AtlasOpen) SendAtlasPreview(tab, "");
    }
}
