using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Luxi;

public partial class BrowserWindow
{
    private const string DownloadsUrl = "luxi://downloads";
    protected virtual string? ChooseDownloadPath(string name)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = name, Title = "Luxi · Save download" };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }
    private const string DownloadHistoryFile = "downloads.json";
    private static readonly string DownloadsLockName = "LuxiBrowser.DownloadHistory." +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(BrowserStore.Root).ToUpperInvariant())));
    private static readonly Lazy<List<DownloadEntry>> ordinaryDownloads = new(() =>
        BrowserStore.Read<List<DownloadRecord>>(DownloadHistoryFile).Select(record => new DownloadEntry(record)).ToList());
    private static Task downloadWrite = Task.CompletedTask;
    private readonly List<DownloadEntry> privateDownloads = [];
    private List<DownloadEntry> Downloads => isPrivate ? privateDownloads : ordinaryDownloads.Value;
    private bool DownloadsVisible => IsDownloadsTab(active) || IsDownloadsTab(comparison);

    private sealed record DownloadRecord(Guid Id, string File, DateTimeOffset Started, CoreWebView2DownloadState State, long Bytes, ulong? Total, string? Destination = null);
    private sealed class DownloadEntry(DownloadRecord record, CoreWebView2DownloadOperation? operation = null)
    {
        internal DownloadRecord Record { get; set; } = record;
        internal CoreWebView2DownloadOperation? Operation { get; set; } = operation;
    }

    private static bool IsDownloadsTab(BrowserTab? tab) => tab?.Data.Url == DownloadsUrl;

    private void ShowDownloads()
    {
        if (htmlChrome)
        {
            var tab = tabs.FirstOrDefault(tab => IsDownloadsTab(tab) && tab.Data.Workspace == workspace);
            if (tab is null) NewTab(DownloadsUrl);
            else SelectTab(tab);
            return;
        }

        var rows = Downloads.Select(entry => new ActionRow(entry.Record.File,
            DescribeDownload(entry), () => { })).ToList();
        rows.Insert(0, new("Clear download history", "", ClearDownloadHistory));
        ShowActions("Downloads", rows);
    }

    private void SendDownloads()
    {
        if (!DownloadsVisible) return;
        SendChrome(new { type = "downloads", items = Downloads.Select(entry => new
        {
            id = entry.Record.Id,
            file = entry.Record.File,
            date = entry.Record.Started.ToLocalTime().ToString("g"),
            bytes = entry.Operation?.BytesReceived ?? entry.Record.Bytes,
            total = entry.Operation?.TotalBytesToReceive ?? entry.Record.Total,
            complete = entry.Operation is null && entry.Record.State == CoreWebView2DownloadState.Completed,
            paused = entry.Operation is { State: CoreWebView2DownloadState.Interrupted, CanResume: true },
            reveal = entry.Record.Destination is not null,
            running = entry.Operation is not null
        }) });
    }

    private void DownloadAction(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("id", out var key)
            || key.ValueKind != JsonValueKind.String || !key.TryGetGuid(out var id)
            || !value.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.String
            || Downloads.FirstOrDefault(item => item.Record.Id == id) is not { } entry) return;
        try
        {
            switch (action.GetString())
            {
                case "pause" when entry.Operation is { State: CoreWebView2DownloadState.InProgress } activeDownload:
                    activeDownload.Pause();
                    break;
                case "resume" when entry.Operation is { CanResume: true } pausedDownload:
                    pausedDownload.Resume();
                    break;
                case "remove" when entry.Operation is null:
                    Downloads.Remove(entry);
                    SaveDownloads(records => records.RemoveAll(record => record.Id == id));
                    break;
                case "reveal" when entry.Operation is null && entry.Record.State == CoreWebView2DownloadState.Completed:
                    var path = entry.Record.Destination;
                    if (path == null || !Path.IsPathFullyQualified(path) || !File.Exists(path))
                    {
                        status.Text = "File moved or removed · " + entry.Record.File;
                        SendChrome(new { type = "transfer-missing", id });
                        return;
                    }
                    var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
                    { UseShellExecute = false };
                    start.ArgumentList.Add("/select,");
                    start.ArgumentList.Add(path);
                    System.Diagnostics.Process.Start(start)?.Dispose();
                    break;
            }
            SendDownloads();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception
            or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            status.Text = "Download action unavailable · " + entry.Record.File;
        }
    }

    private static string DescribeDownload(DownloadEntry entry)
    {
        var operation = entry.Operation;
        var record = entry.Record;
        long bytes = operation?.BytesReceived ?? record.Bytes;
        ulong? total = operation?.TotalBytesToReceive ?? record.Total;
        string progress = total is > 0 ? (bytes / (double)total.Value).ToString("P0") : $"{bytes:N0} bytes";
        string state = operation is not null ? "Downloading" : record.State.ToString();
        return state + " · " + progress;
    }

    private void ClearDownloadHistory()
    {
        if (!Downloads.Any(entry => entry.Operation is null)) return;
        if (!ConfirmHistoryDeletion("Clear download history?", "This removes finished downloads from the list. Files and active downloads are kept.")) return;
        var removed = Downloads.Where(entry => entry.Operation is null).Select(entry => entry.Record.Id).ToHashSet();
        Downloads.RemoveAll(entry => entry.Operation is null);
        SaveDownloads(records => records.RemoveAll(record => removed.Contains(record.Id)));
        SendDownloads();
    }

    private void CancelDownload(Guid id) =>
        Downloads.FirstOrDefault(entry => entry.Record.Id == id)?.Operation?.Cancel();

    private void SaveDownload(DownloadRecord record) => SaveDownloads(records =>
    {
        int index = records.FindIndex(item => item.Id == record.Id);
        if (index >= 0) records[index] = record;
        else records.Insert(0, record);
    });

    private void SaveDownloads(Action<List<DownloadRecord>> update)
    {
        if (isPrivate) return;
        downloadWrite = WriteDownloads(downloadWrite, update);
    }

    private async Task WriteDownloads(Task pending, Action<List<DownloadRecord>> update)
    {
        await pending;
        try
        {
            await Task.Run(() =>
            {
                using var writeLock = new Mutex(false, DownloadsLockName);
                try { writeLock.WaitOne(); }
                catch (AbandonedMutexException) { }
                try
                {
                    var records = BrowserStore.Read<List<DownloadRecord>>(DownloadHistoryFile);
                    update(records);
                    BrowserStore.WriteAtomic(DownloadHistoryFile, JsonSerializer.Serialize(records, BrowserStore.Json), keepBackup: false);
                }
                finally { writeLock.ReleaseMutex(); }
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!closing) status.Text = "Luxi could not save download history. " + ex.Message;
        }
    }
}
