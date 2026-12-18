using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace Luxi;

public partial class BrowserWindow
{
    private bool receiptOpen;
    private sealed record Receipt(string Installed, string? Previous);

    private void ShowUpdateReceipt(bool manual = false)
    {
        if (isPrivate && !manual) return;
        string version = ReleaseUpdates.CurrentVersion.ToString(3);
        string file = ReleaseUpdates.IsBeta ? "beta-version.json" : "stable-version.json";
        string? previous = null;
        bool updated = false;
        if (!isPrivate)
        {
            try
            {
                string path = Path.Combine(BrowserStore.Root, file);
                var saved = File.Exists(path) ? JsonSerializer.Deserialize<Receipt>(File.ReadAllText(path)) : null;
                if (saved?.Installed == version) previous = saved.Previous;
                else
                {
                    if (Version.TryParse(saved?.Installed, out var old))
                    {
                        updated = old < Version.Parse(version);
                        if (updated) previous = saved!.Installed;
                    }
                    else if (ReleaseUpdates.IsBeta)
                        (updated, previous) = LegacyUpgrade(Version.Parse(version));
                    BrowserStore.WriteAtomic(file, JsonSerializer.Serialize(new Receipt(version, previous)), false);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }
        if (!manual && !updated) return;
        chromeView?.Focus();
        receiptOpen = true;
        SendChrome(new { type = "receipt", version, previous, success = !manual, beta = ReleaseUpdates.IsBeta });
    }

    // Old helpers left the applied package beside their script. Read only its short
    // dependency manifest. A download without a helper is not an applied update.
    private static (bool, string?) LegacyUpgrade(Version current)
    {
        var root = BrowserStore.Root;
        var updates = Path.Combine(root, "Updates");
        var settings = Path.Combine(root, "settings.json");
        if (!File.Exists(settings)) return (false, null);
        using var prefs = JsonDocument.Parse(File.ReadAllText(settings));
        if (prefs.RootElement.TryGetProperty("ClockStyle", out _)) return (true, "0.1.0");
        if (!Directory.Exists(updates)) return (false, null);
        bool found = false;
        foreach (var dir in new DirectoryInfo(updates).EnumerateDirectories()
            .Where(d => Guid.TryParseExact(d.Name, "N", out _) && File.Exists(Path.Combine(d.FullName, "Apply-LuxiUpdate.ps1")))
            .OrderByDescending(d => d.CreationTimeUtc).Take(32))
        {
            try
            {
                using var zip = ZipFile.OpenRead(Path.Combine(dir.FullName, "luxi-update-win-x64.zip"));
                if (zip.GetEntry("LuxiBrowser.deps.json") is not { Length: <= 262144 } entry) continue;
                using var stream = entry.Open();
                using var doc = JsonDocument.Parse(stream);
                if (!doc.RootElement.TryGetProperty("libraries", out var libs)) continue;
                foreach (var lib in libs.EnumerateObject())
                {
                    if (!lib.Name.StartsWith("LuxiBrowser/", StringComparison.Ordinal) ||
                        !lib.Name.EndsWith("-beta", StringComparison.Ordinal) ||
                        !Version.TryParse(lib.Name[12..^5], out var v)) continue;
                    if (v == current) found = true;
                    else if (v < current && v < new Version(0,1,0)) return (true, v.ToString());
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
            { continue; }
        }
        return (found, null);
    }
}
