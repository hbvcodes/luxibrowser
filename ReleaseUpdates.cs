using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace Luxi;

internal static class ReleaseUpdates
{
    private const string Repository = "hbvcodes/luxibrowser";
    private const long MaxInstallerSize = 200 * 1024 * 1024;
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    internal static Version CurrentVersion => typeof(App).Assembly.GetName().Version!;
    internal sealed record Update(Version Version, Uri Installer, long Size, byte[] Digest);
    private sealed record Release(
        [property: JsonPropertyName("tag_name")] string Tag, bool Draft, bool Prerelease, Asset[] Assets);
    private sealed record Asset(string Name, long Size, string State, string? Digest,
        [property: JsonPropertyName("browser_download_url")] string DownloadUrl);
    private static readonly JsonSerializerOptions GitHubJson = new() { PropertyNameCaseInsensitive = true };

    internal static async Task<Update?> Check(Version installed)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("LuxiBrowser/" + CurrentVersion.ToString(3));
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await Client.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
        var release = await JsonSerializer.DeserializeAsync<Release>(body, GitHubJson, timeout.Token);
        if (release is null || release.Draft || release.Prerelease || release.Tag is not { Length: > 1 } tag ||
            tag[0] != 'v' || !Version.TryParse(tag[1..], out var version) || version.Build < 0 || version.Revision >= 0)
            throw new InvalidDataException("GitHub did not return a supported stable Luxi release.");
        if (new Version(version.Major, version.Minor, version.Build, 0) <= installed) return null;

        var asset = release.Assets?.FirstOrDefault(item => item.Name == "setup.exe" && item.State == "uploaded");
        string expected = $"https://github.com/{Repository}/releases/download/{tag}/setup.exe";
        var digest = asset?.Digest;
        if (asset is null || asset.Size is <= 0 or > MaxInstallerSize || asset.DownloadUrl != expected ||
            digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal))
            throw new InvalidDataException("The GitHub release lacks a verified Luxi installer.");
        return new Update(version, new Uri(expected), asset.Size, Convert.FromHexString(digest[7..]));
    }

    internal static async Task<string> Download(Update update, IProgress<int> progress)
    {
        string folder = Path.Combine(BrowserStore.Root, "Updates", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "LuxiUpdate.exe");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(25));
        try
        {
            using var response = await Client.GetAsync(update.Installer, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long length && length != update.Size)
                throw new InvalidDataException("The installer size differs from the GitHub release.");
            await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using var destination = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[65536];
            long bytes = 0;
            int reported = -1;
            while (await source.ReadAsync(buffer.AsMemory(), timeout.Token) is int read && read > 0)
            {
                bytes += read;
                if (bytes > update.Size) throw new InvalidDataException("The installer exceeded the GitHub release size.");
                hash.AppendData(buffer, 0, read);
                await destination.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                int percent = (int)(100 * bytes / update.Size);
                if (percent != reported) progress.Report(reported = percent);
            }
            if (bytes != update.Size || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), update.Digest))
                throw new InvalidDataException("The installer did not match the SHA-256 checksum on GitHub.");
            return file;
        }
        catch
        {
            File.Delete(file);
            Directory.Delete(folder);
            throw;
        }
    }
}

public partial class BrowserWindow
{
    private static bool updatingRelease;
    private const string UpdatesTitle = "Luxi updates";

    private void ShowUpdatePanel(IReadOnlyList<ActionRow> rows, string message)
    {
        if (htmlChrome) DisplayChromePanel(UpdatesTitle, rows, message);
        else ShowActions(UpdatesTitle, rows, message);
    }

    private async void CheckForUpdates()
    {
        if (closing || updatingRelease) return;
        updatingRelease = true;
        ShowUpdatePanel([], "Checking GitHub Releases…");
        try
        {
            var update = await ReleaseUpdates.Check(ReleaseUpdates.CurrentVersion);
            if (closing) return;
            if (update is null)
                ShowUpdatePanel([], $"Luxi {ReleaseUpdates.CurrentVersion.ToString(3)} is up to date.");
            else
                ShowUpdatePanel([new("Download update", "", () => DownloadUpdate(update))],
                    $"Luxi {update.Version} is available.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or FormatException or JsonException or OperationCanceledException)
        {
            if (!closing) ShowUpdatePanel([new("Try again", "", CheckForUpdates)], "Could not check GitHub. " + ex.Message);
        }
        finally { updatingRelease = false; }
    }

    private async void DownloadUpdate(ReleaseUpdates.Update update)
    {
        if (closing || updatingRelease) return;
        updatingRelease = true;
        ShowUpdatePanel([], $"Downloading Luxi {update.Version}…");
        try
        {
            var progress = new Progress<int>(percent =>
            {
                if (!closing) status.Text = $"Downloading Luxi {update.Version} · {percent}%";
            });
            string installer = await ReleaseUpdates.Download(update, progress);
            if (!closing) ShowUpdatePanel([new("Close Luxi and install", "", () => InstallUpdate(installer))],
                $"Luxi {update.Version} is ready. Open Luxi windows will close and the installer will open.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!closing) ShowUpdatePanel([new("Retry download", "", () => DownloadUpdate(update))],
                "Could not download the update. " + ex.Message);
        }
        finally { updatingRelease = false; }
    }

    private void InstallUpdate(string installer)
    {
        if (Application.Current is not App app) return;
        app.UpdateInstaller = installer;
        foreach (var window in app.Windows.OfType<BrowserWindow>().ToArray()) window.Close();
    }
}
