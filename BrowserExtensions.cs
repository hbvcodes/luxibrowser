using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace Luxi;

public partial class BrowserWindow
{
    private Canvas? extensionLayer;
    private Border? extensionPopup;
    private WebView2CompositionControl? extensionPopupView;
    private string? extensionPopupId;
    private Rect extensionAnchor = Rect.Empty;
    private bool managingExtensions;

    private sealed record ExtensionManifest(string Name, string? PopupPage, string? SidebarPage, string? OptionsPage,
        IReadOnlyList<string> Permissions, bool CanChangeProxy);
    private sealed record ManagedExtension(string Id, string Name, bool Enabled);
    private static string ImportRoot => Path.Combine(BrowserStore.Root, "Imported Extensions");

    private List<ActionRow> ExtensionImportRows() =>
    [
        new("Install from Chrome Web Store", "Listing link or extension ID", ImportStoreExtension),
        new("Import from Chrome", "Installed folder", () => LoadExtension(importFromChrome: true)),
        new("Load unpacked", "Choose a folder", () => LoadExtension(importFromChrome: false))
    ];

    private void ShowExtensionPanel(string title, IReadOnlyList<ActionRow> rows, string? message = null)
    {
        if (htmlChrome) DisplayChromePanel(title, rows, message);
        else ShowActions(title, rows, message);
    }

    private void ShowExtensions()
    {
        if (isPrivate)
        {
            status.Text = "Extensions are available in ordinary Luxi windows.";
            return;
        }
        RunExtensionAction(RefreshExtensions);
    }

    private async void RunExtensionAction(Func<Task> action)
    {
        if (managingExtensions || closing || isPrivate) return;
        managingExtensions = true;
        try { await action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException or COMException)
        {
            if (!closing)
                ShowExtensionPanel("Manage extensions", ExtensionImportRows(), ex.Message);
        }
        finally { managingExtensions = false; }
    }

    private async Task<T> WithExtensionProfile<T>(Func<CoreWebView2Profile, Task<T>> action)
    {
        var shared = await GetEnvironment();
        ObjectDisposedException.ThrowIf(closing, this);
        knownEnvironments.Add(shared);
        if (Content is not Grid host) throw new InvalidOperationException("The browser profile is still starting.");

        using var view = new WebView2CompositionControl
        {
            Width = 1, Height = 1, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        host.Children.Insert(0, view);
        try
        {
            await view.EnsureCoreWebView2Async(shared, shared.CreateCoreWebView2ControllerOptions());
            ObjectDisposedException.ThrowIf(closing, this);
            return await action(view.CoreWebView2.Profile);
        }
        finally { host.Children.Remove(view); }
    }

    private Task<ManagedExtension[]> ReadManagedExtensions() => WithExtensionProfile(async profile =>
        {
            var installed = await profile.GetBrowserExtensionsAsync();
            return installed
                .OrderBy(extension => extension.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(extension => new ManagedExtension(extension.Id, extension.Name, extension.IsEnabled)).ToArray();
        });

    private async Task RefreshExtensions()
    {
        var extensions = await ReadManagedExtensions();
        if (closing) return;
        ScheduleChromeState();
        if (IsStoreVisible) SendToolbarExtensions();
        foreach (var tab in tabs) RefreshListing(tab.View?.CoreWebView2);
        var rows = ExtensionImportRows();
        rows.AddRange(extensions.Select(extension => new ActionRow(extension.Name, extension.Enabled ? "Enabled" : "Disabled",
                () => ShowExtensionDetails(extension.Id, extension.Name, extension.Enabled))));
        ShowExtensionPanel("Manage extensions", rows);
    }

    private async void SendToolbarExtensions()
    {
        if (isPrivate || closing) return;
        try
        {
            var extensions = await ReadManagedExtensions();
            SendChrome(new { type = "toolbar-extensions", items = extensions.Select(extension => new
            {
                id = extension.Id, name = extension.Name, enabled = extension.Enabled
            }) });
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            SendChrome(new { type = "toolbar-extensions", items = Array.Empty<object>() });
            if (!closing) status.Text = "Could not load extensions.";
        }
    }

    private void OpenToolbarExtension(string id) => RunExtensionAction(async () =>
    {
        var extension = (await ReadManagedExtensions()).FirstOrDefault(item => item.Id == id);
        if (extension is null || closing) return;
        if (!library.ExtensionFolders.TryGetValue(id, out var folder))
        {
            ShowExtensionDetails(id, extension.Name, extension.Enabled);
            return;
        }
        var manifest = ReadExtensionManifest(folder);
        if (extension.Enabled && (manifest.PopupPage ?? manifest.SidebarPage ?? manifest.OptionsPage) is { } path)
            await OpenExtensionControls(id, extension.Name, path, sizeToContent: path == manifest.PopupPage);
        else
            ShowExtensionDetails(id, extension.Name, extension.Enabled);
    });

    private void LoadExtension(bool importFromChrome) => RunExtensionAction(async () =>
    {
        var picker = new OpenFolderDialog { Title = "Choose the folder containing manifest.json" };
        if (importFromChrome)
        {
            string chromeProfiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Google", "Chrome", "User Data");
            string defaults = Path.Combine(chromeProfiles, "Default", "Extensions");
            if (Directory.Exists(defaults)) picker.InitialDirectory = defaults;
            else if (Directory.Exists(chromeProfiles)) picker.InitialDirectory = chromeProfiles;
        }
        if (picker.ShowDialog(this) != true) { await RefreshExtensions(); return; }
        string folder = picker.FolderName;
        var manifest = ReadExtensionManifest(folder);
        if (PromptInChrome("Load " + manifest.Name + "?", ExtensionPermissionSummary(manifest), confirmOnly: true) is null)
        {
            if (!closing) await RefreshExtensions();
            return;
        }

        string? copy = importFromChrome ? Path.Combine(ImportRoot, Guid.NewGuid().ToString("N")) : null;
        try
        {
            if (copy is not null)
            {
                await Task.Run(() => CopyExtensionFolder(folder, copy, root: true));
                folder = copy;
            }
            var installed = await WithExtensionProfile(async profile =>
            {
                var extension = await profile.AddBrowserExtensionAsync(folder);
                return (extension.Id, extension.Name);
            });
            library.ExtensionFolders.TryGetValue(installed.Id, out var previous);
            library.ExtensionFolders[installed.Id] = folder;
            copy = null;
            if (previous != folder) DeleteImport(previous);
            Changed();
            if (!closing) status.Text = "Loaded " + installed.Name;
        }
        finally { DeleteImport(copy); }
        if (closing) return;
        await RefreshExtensions();
    });

    private void ShowExtensionDetails(string id, string name, bool enabled)
    {
        var rows = new List<ActionRow>();
        string? entry = null;
        string? sidebar = null;
        bool sizeToContent = false;
        if (enabled && library.ExtensionFolders.TryGetValue(id, out string? folder))
        {
            try
            {
                var manifest = ReadExtensionManifest(folder);
                entry = manifest.PopupPage ?? manifest.OptionsPage;
                sizeToContent = manifest.PopupPage is not null;
                sidebar = manifest.SidebarPage;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
            { status.Text = "The extension folder or manifest is unavailable."; }
        }

        if (sidebar is not null)
            rows.Add(new("Open extension sidebar", "",
                () => RunExtensionAction(() => OpenExtensionControls(id, name, sidebar))));
        if (entry is not null && entry != sidebar)
            rows.Add(new("Open extension controls", "", () => RunExtensionAction(() => OpenExtensionControls(id, name, entry, sizeToContent))));
        rows.Add(new(enabled ? "Disable extension" : "Enable extension", "",
            () => ChangeExtension(id, name, enabled ? "disable" : "enable")));
        rows.Add(new("Remove extension", "", () => ChangeExtension(id, name, "remove")));
        rows.Add(new("Back to extensions", "", ShowExtensions));
        ShowExtensionPanel(name, rows);
    }

    private void ChangeExtension(string id, string name, string change) => RunExtensionAction(async () =>
    {
        if (change == "remove" && PromptInChrome("Remove " + name + "?", "Remove the extension from this Luxi profile?", confirmOnly: true) is null)
        {
            if (!closing) await RefreshExtensions();
            return;
        }

        if (change != "enable" && extensionPopupId == id) CloseExtensionPopup();
        await WithExtensionProfile(async profile =>
        {
            var installed = await profile.GetBrowserExtensionsAsync();
            var extension = installed.FirstOrDefault(item => item.Id == id);
            if (extension is null) return false;
            if (change == "remove") await extension.RemoveAsync();
            else await extension.EnableAsync(change == "enable");
            return true;
        });
        if (closing) return;
        if (change == "remove" && library.ExtensionFolders.Remove(id, out string? folder))
        {
            DeleteImport(folder);
            Changed();
        }
        await RefreshExtensions();
    });

    private static ExtensionManifest ReadExtensionManifest(string folder)
    {
        var manifest = new FileInfo(Path.Combine(folder, "manifest.json"));
        if (!manifest.Exists) throw new FileNotFoundException("Choose the folder containing manifest.json.");
        if (manifest.Length > 1024 * 1024) throw new JsonException("The extension manifest exceeds 1 MiB.");
        using var file = manifest.OpenRead();
        using var document = JsonDocument.Parse(file);
        var root = document.RootElement;
        string name = ResolveExtensionName(folder, root);
        string? popup = null;
        foreach (string member in new[] { "action", "browser_action", "page_action" })
            if (root.TryGetProperty(member, out var property) && GetManifestString(property, "default_popup") is { Length: > 0 } path)
            {
                popup = path;
                break;
            }

        string? options = root.TryGetProperty("options_ui", out var optionsUi) ? GetManifestString(optionsUi, "page") : null;
        options ??= GetManifestString(root, "options_page");
        string? sidebar = root.TryGetProperty("side_panel", out var sidePanel) ? GetManifestString(sidePanel, "default_path") : null;
        var permissions = new HashSet<string>(StringComparer.Ordinal);
        void ReadPermissions(JsonElement node, string member)
        {
            if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(member, out var value) || value.ValueKind != JsonValueKind.Array) return;
            foreach (var item in value.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } permission)
                    permissions.Add(permission);
        }

        ReadPermissions(root, "permissions");
        ReadPermissions(root, "host_permissions");
        ReadPermissions(root, "optional_permissions");
        ReadPermissions(root, "optional_host_permissions");
        if (root.TryGetProperty("content_scripts", out var scripts) && scripts.ValueKind == JsonValueKind.Array)
            foreach (var script in scripts.EnumerateArray()) ReadPermissions(script, "matches");
        string[] preview = permissions.Order().Take(20).ToArray();
        return new ExtensionManifest(name, popup, sidebar, options, permissions.Count > preview.Length
            ? [.. preview, $"and {permissions.Count - preview.Length} more"] : preview, permissions.Contains("proxy"));
    }

    private static string ExtensionPermissionSummary(ExtensionManifest manifest)
    {
        string permissions = manifest.Permissions.Count == 0 ? "This extension lists no permissions."
            : "Requested and optional permissions\n" + string.Join("\n", manifest.Permissions);
        return manifest.CanChangeProxy ? permissions + "\n\nThis extension can change how Luxi routes browsing traffic." : permissions;
    }

    private static string ResolveExtensionName(string folder, JsonElement manifest)
    {
        string name = GetManifestString(manifest, "name") ?? "Chrome extension";
        if (name.StartsWith("__MSG_", StringComparison.Ordinal) && name.EndsWith("__", StringComparison.Ordinal) &&
            name.Length > 8 && GetManifestString(manifest, "default_locale") is { Length: > 0 and <= 30 } locale &&
            locale.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            var messages = new FileInfo(Path.Combine(folder, "_locales", locale, "messages.json"));
            if (messages.Exists && messages.Length <= 1024 * 1024)
            {
                using var input = messages.OpenRead();
                using var local = JsonDocument.Parse(input);
                string key = name[6..^2];
                if (local.RootElement.ValueKind == JsonValueKind.Object)
                    foreach (var item in local.RootElement.EnumerateObject())
                        if (item.Name.Equals(key, StringComparison.OrdinalIgnoreCase))
                        {
                            name = GetManifestString(item.Value, "message") ?? "Chrome extension";
                            break;
                        }
            }
        }
        string title = string.Concat(name.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)).Trim();
        return title.Length == 0 || title.StartsWith("__MSG_", StringComparison.Ordinal)
            ? "Chrome extension" : title[..Math.Min(120, title.Length)];
    }

    private static void CopyExtensionFolder(string source, string target, bool root = false)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("An extension folder or file points outside the selected folder.");
        Directory.CreateDirectory(target);
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            string name = Path.GetFileName(entry);
            if (root && name.Equals("_metadata", StringComparison.OrdinalIgnoreCase)) continue;
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("An extension folder or file points outside the selected folder.");
            string destination = Path.Combine(target, name);
            if ((attributes & FileAttributes.Directory) != 0) CopyExtensionFolder(entry, destination);
            else File.Copy(entry, destination);
        }
    }

    private static void DeleteImport(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        try
        {
            string path = Path.GetFullPath(folder);
            if (!string.Equals(Path.GetDirectoryName(path), Path.GetFullPath(ImportRoot), StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(Path.GetFileName(path), "N", out _) || !Directory.Exists(path) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return;
            Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { System.Diagnostics.Debug.WriteLine(ex); }
    }

    private static string? GetManifestString(JsonElement node, string item) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(item, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static bool IsExtensionPage(string address, string id) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "chrome-extension" && uri.Host == id;

    private void CloseExtensionPopup()
    {
        if (extensionPopup is not { } popup) return;
        extensionPopup = null;
        extensionPopupId = null;
        extensionLayer?.Children.Remove(popup);
        extensionPopupView?.Dispose();
        extensionPopupView = null;
    }

    private void PositionExtensionPopup()
    {
        if (extensionPopup is not { } popup || extensionLayer is not { ActualWidth: > 16, ActualHeight: > 16 } layer) return;
        const double gap = 8;
        double width = Math.Min(popup.MaxWidth, layer.ActualWidth - 2 * gap);
        double right = extensionAnchor.IsEmpty ? layer.ActualWidth - gap : extensionAnchor.Right;
        double top = extensionAnchor.IsEmpty ? Math.Max(gap, chromeBounds.Y) : extensionAnchor.Bottom + gap;
        top = Math.Clamp(top, gap, Math.Max(gap, layer.ActualHeight - 164));
        popup.Width = width;
        popup.Height = Math.Min(popup.MaxHeight, Math.Max(1, layer.ActualHeight - top - gap));
        Canvas.SetLeft(popup, Math.Clamp(right - width, gap, Math.Max(gap, layer.ActualWidth - width - gap)));
        Canvas.SetTop(popup, top);
    }

    private async Task OpenExtensionControls(string id, string name, string path, bool sizeToContent = false)
    {
        if (!Uri.TryCreate(new Uri("chrome-extension://" + id + "/"), path, out var address) ||
            !IsExtensionPage(address.AbsoluteUri, id))
            throw new InvalidOperationException("The extension does not declare a local controls page.");

        if (extensionLayer is not { } layer) throw new InvalidOperationException("The extension popup is unavailable.");
        CloseExtensionPopup();
        CloseChromePanel();
        var shared = await GetEnvironment();
        if (closing) return;
        var view = new WebView2CompositionControl { DefaultBackgroundColor = System.Drawing.Color.White };
        var popup = new Border
        {
            Background = ColorBrush("#161619"),
            BorderBrush = ColorBrush("#555558"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(5),
            MaxWidth = 438,
            MaxHeight = 500,
            Child = view
        };
        AutomationProperties.SetName(popup, name);
        extensionPopup = popup;
        extensionPopupView = view;
        extensionPopupId = id;
        layer.Children.Add(popup);
        PositionExtensionPopup();
        try
        {
            await view.EnsureCoreWebView2Async(shared, shared.CreateCoreWebView2ControllerOptions());
            if (extensionPopup != popup) return;
            var core = view.CoreWebView2;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            var installed = await core.Profile.GetBrowserExtensionsAsync();
            if (extensionPopup != popup) return;
            if (!installed.Any(item => item.Id == id && item.IsEnabled))
                throw new InvalidOperationException("Enable the extension before opening its controls.");

            core.NavigationStarting += (_, e) =>
            {
                if (IsExtensionPage(e.Uri, id)) return;
                e.Cancel = true;
                OpenExternalExtensionLink(e.Uri);
            };
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (IsExtensionPage(e.Uri, id))
                {
                    string destination = e.Uri;
                    Dispatcher.BeginInvoke(() => { if (extensionPopup == popup) core.Navigate(destination); });
                }
                else OpenExternalExtensionLink(e.Uri);
            };
            core.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess && extensionPopup == popup)
                {
                    CloseExtensionPopup();
                    status.Text = name + " · Controls could not load";
                }
                else if (sizeToContent && extensionPopup == popup) await FitExtensionPopup(core, popup);
            };
            core.Navigate(address.AbsoluteUri);
            view.Focus();
        }
        catch
        {
            if (extensionPopup == popup) CloseExtensionPopup();
            throw;
        }
    }

    private async Task FitExtensionPopup(CoreWebView2 core, Border popup)
    {
        try
        {
            string json = await core.ExecuteScriptAsync("""
                (() => {
                  if (!document.body) return null;
                  const bounds = Array.from(document.body.children, child => child.getBoundingClientRect())
                    .filter(rect => rect.width > 0 && rect.height > 0);
                  const height = bounds.length ? Math.max(...bounds.map(rect => rect.bottom)) : document.body.scrollHeight;
                  return [Math.max(document.body.scrollWidth, document.documentElement.scrollWidth), height];
                })()
                """);
            using var dimensions = JsonDocument.Parse(json);
            if (extensionPopup != popup || dimensions.RootElement is not { ValueKind: JsonValueKind.Array } array ||
                array.GetArrayLength() != 2 || !array[0].TryGetDouble(out double width) ||
                !array[1].TryGetDouble(out double height) || !double.IsFinite(width) || !double.IsFinite(height)) return;
            popup.MaxWidth = Math.Clamp(width + 12, 300, 480);
            popup.MaxHeight = Math.Clamp(height + 22, 180, 500);
            PositionExtensionPopup();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or JsonException) { }
    }

    private void OpenExternalExtensionLink(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            Dispatcher.BeginInvoke(() =>
            {
                if (closing) return;
                CloseExtensionPopup();
                NewTab(uri.AbsoluteUri);
            });
    }
}
