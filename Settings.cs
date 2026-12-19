using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

namespace Luxi;

public partial class BrowserWindow
{
    private void ShowSettings(string query = "")
    {
        if (isPrivate)
        {
            status.Text = "Open Settings in an ordinary Luxi window.";
            return;
        }
        if (htmlChrome)
        {
            if (chromePanel?.Title == "Settings" && query.Length == 0) CloseChromePanel();
            else ShowChromeSettings(query);
            return;
        }
        var dock = new DockPanel { Margin = new Thickness(15) };
        var search = new TextBox { Text = query, Height = 36, ToolTip = "Search settings" };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search settings");
        var field = SearchField(search, "Search settings", "\uE721");
        field.Margin = new Thickness(0, 0, 0, 12);
        DockPanel.SetDock(field, Dock.Top);
        dock.Children.Add(field);
        string[] sections = ["Appearance", "Memory", "Startup and search", "Import and export"];
        var navigation = new ListBox { ItemsSource = sections, Width = 151, Margin = new Thickness(0, 0, 13, 0), SelectedIndex = 0 };
        System.Windows.Automation.AutomationProperties.SetName(navigation, "Settings sections");
        DockPanel.SetDock(navigation, Dock.Left);
        dock.Children.Add(navigation);
        var stack = new StackPanel { Margin = new Thickness(4, 0, 10, 6) };
        var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        dock.Children.Add(scroll);
        var window = PanelWindow("Settings", dock, 770, 685);
        window.MinWidth = 545;
        bool Includes(int section, string terms) => string.IsNullOrWhiteSpace(search.Text)
            ? navigation.SelectedIndex == section
            : Matches(search.Text, terms);

        void Render()
        {
            stack.Children.Clear();
            var defaults = new Preferences();
            window.Resources["Accent"] = FindResource("Accent");
            if (Includes(0, "appearance accent wallpaper background image fit layout vertical horizontal sidebar speed dial columns"))
            {
                Header("Appearance", () =>
                {
                    preferences.Accent = defaults.Accent;
                    preferences.DialWallpaper = preferences.FrameWallpaper = "";
                    preferences.WallpaperFit = defaults.WallpaperFit;
                    preferences.VerticalTabs = preferences.SidebarRight = false;
                    preferences.SidebarWidth = defaults.SidebarWidth;
                    preferences.DialColumns = defaults.DialColumns;
                    ApplyAppearance(); Changed(); Render();
                });
                var preview = new Border
                {
                    CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 11),
                    Padding = new Thickness(11)
                };
                preview.SetResourceReference(Border.BorderBrushProperty, "Line");
                preview.SetResourceReference(Border.BackgroundProperty, "Field");
                var samples = new UniformGrid { Columns = 2 };
                AddSample("Browser frame", frameBrush);
                AddSample("Speed Dial", dialBrush);
                preview.Child = samples;
                stack.Children.Add(preview);

                void AddSample(string label, Brush? wallpaper)
                {
                    var sample = new Grid { Height = 60, Margin = new Thickness(3) };
                    sample.SetResourceReference(Panel.BackgroundProperty, "Control");
                    if (wallpaper is not null)
                    {
                        var image = wallpaper.Clone();
                        image.Opacity = label == "Browser frame" ? .28 : .40;
                        sample.Children.Add(new Border { Background = image });
                    }
                    var caption = IconLabel(label == "Browser frame" ? "\uE737" : "\uE8A5", label, 13);
                    ((TextBlock)caption.Children[0]).SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                    caption.HorizontalAlignment = HorizontalAlignment.Center;
                    caption.VerticalAlignment = VerticalAlignment.Center;
                    sample.Children.Add(caption);
                    samples.Children.Add(sample);
                }
                Check("Show vertical tabs", preferences.VerticalTabs, value => { preferences.VerticalTabs = value; ApplyAppearance(); });
                Check("Place vertical tabs on the right", preferences.SidebarRight, value => { preferences.SidebarRight = value; ApplyAppearance(); });
                Number("Sidebar width", preferences.SidebarWidth, 145, 350, value => { preferences.SidebarWidth = value; RebuildLayout(); });
                Number("Speed Dial columns", preferences.DialColumns, 2, 8, value => { preferences.DialColumns = value; UpdateHost(); });
                TextSetting("Accent color", preferences.Accent, value =>
                {
                    if (value.Length != 7 || !value.StartsWith('#') || value[1..].Any(character => !Uri.IsHexDigit(character))) return false;
                    preferences.Accent = value;
                    ApplyAppearance();
                    return true;
                });
                ImageSetting("Speed Dial background", preferences.DialWallpaper, value => preferences.DialWallpaper = value);
                ImageSetting("Browser frame background", preferences.FrameWallpaper, value => preferences.FrameWallpaper = value);
                Choice("Background scaling", ["Fill", "Fit", "Center", "Crop"], preferences.WallpaperFit, value =>
                {
                    preferences.WallpaperFit = value; ApplyAppearance();
                });
            }
            if (Includes(1, "memory resource performance balanced low memory live cap idle suspend unload"))
            {
                Header("Memory", () =>
                {
                    preferences.LowMemory = defaults.LowMemory;
                    preferences.LiveCap = defaults.LiveCap;
                    preferences.IdleSeconds = defaults.IdleSeconds;
                    Changed(); Render();
                });
                Choice("Preset", ["Low Memory", "Balanced"], preferences.LowMemory ? "Low Memory" : "Balanced", value =>
                {
                    preferences.LowMemory = value == "Low Memory";
                    preferences.LiveCap = preferences.LowMemory ? 2 : 6;
                    preferences.IdleSeconds = preferences.LowMemory ? 45 : 120;
                    Render();
                });
                Number("Ordinary live-view soft cap", preferences.LiveCap, 1, 20, value => preferences.LiveCap = value);
                Number("Idle time in seconds", preferences.IdleSeconds, 5, 3600, value => preferences.IdleSeconds = value);
            }
            if (Includes(2, "startup session restore protected reopen homepage search engine aliases background notifications tray"))
            {
                Header("Startup and search", () =>
                {
                    preferences.RestoreSession = defaults.RestoreSession;
                    preferences.BackgroundNotifications = defaults.BackgroundNotifications;
                    preferences.RestoreProtected = defaults.RestoreProtected;
                    preferences.Homepage = defaults.Homepage;
                    preferences.SearchUrl = defaults.SearchUrl;
                    Changed(); Render();
                });
                Check("Restore previous session", preferences.RestoreSession, value => preferences.RestoreSession = value);
                stack.Children.Add(MakeButton("Set Luxi as default browser", SetDefaultBrowser));
                stack.Children.Add(MakeButton("Luxi Account & vault", ShowAccounts));
                Check("Keep Luxi in the tray when notification tabs are open", preferences.BackgroundNotifications, value => preferences.BackgroundNotifications = value);
                Check("Reopen protected tabs at startup", preferences.RestoreProtected, value => preferences.RestoreProtected = value);
                TextSetting("Homepage", preferences.Homepage, value =>
                {
                    if (value.Length > 0 && !IsWebUrl(value)) return false;
                    preferences.Homepage = value;
                    return true;
                });
                TextSetting("Search URL with {query}", preferences.SearchUrl, value =>
                {
                    if (!value.Contains("{query}") || !IsWebUrl(value.Replace("{query}", "luxi"))) return false;
                    preferences.SearchUrl = value;
                    return true;
                });
                stack.Children.Add(new TextBlock { Text = "Address-bar aliases  ·  g for Google  ·  ddg for DuckDuckGo", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 9) });
            }
            if (Includes(3, "settings export import backup json"))
            {
                Header("Import and export", null);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal };
                buttons.Children.Add(MakeButton("Export settings", () =>
                {
                    var dialog = new SaveFileDialog { Filter = "Luxi settings (*.json)|*.json", FileName = "luxi-settings.json" };
                    if (dialog.ShowDialog(window) != true) return;
                    try { File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(preferences, BrowserStore.Json)); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { LuxiDialog(window, ex.Message, "Export settings"); }
                }));
                buttons.Children.Add(MakeButton("Import settings", () =>
                {
                    var dialog = new OpenFileDialog { Filter = "Luxi settings (*.json)|*.json" };
                    if (dialog.ShowDialog(window) != true) return;
                    try
                    {
                        if (new FileInfo(dialog.FileName).Length > 1048576) throw new JsonException("Settings file exceeds 1 MiB.");
                        var imported = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(dialog.FileName), BrowserStore.Json);
                        if (imported is null || imported.Version != 1 || imported.Homepage is null ||
                            imported.SearchUrl is null || imported.Accent is null || imported.DialWallpaper is null ||
                            imported.FrameWallpaper is null || imported.WallpaperFit is null ||
                            (imported.Homepage.Length > 0 && !IsWebUrl(imported.Homepage)) ||
                            !imported.SearchUrl.Contains("{query}") || !IsWebUrl(imported.SearchUrl.Replace("{query}", "luxi")))
                            throw new JsonException("The file does not contain supported Luxi settings.");
                        var updated = typeof(Preferences).GetProperties()
                            .Where(property => !Equals(property.GetValue(preferences), property.GetValue(imported))).ToArray();
                        if (updated.Length == 0)
                        {
                            LuxiDialog(window, "These settings already match.", "Import settings");
                            return;
                        }
                        string changes = string.Join("\n", updated.Select(property => $"{property.Name}: {property.GetValue(preferences)} → {property.GetValue(imported)}"));
                        if (!LuxiDialog(window, changes, "Apply these settings?", "Apply")) return;
                        foreach (var property in updated) property.SetValue(preferences, property.GetValue(imported));
                        ApplyAppearance(); Changed(); Render();
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                    { LuxiDialog(window, ex.Message, "Import settings"); }
                }));
                stack.Children.Add(buttons);
            }
            if (stack.Children.Count == 0)
                stack.Children.Add(new TextBlock { Text = "No settings match your search.", Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
        }

        void Header(string title, Action? reset)
        {
            var row = new DockPanel { Margin = new Thickness(0, 12, 0, 6) };
            if (reset is not null)
            {
                var button = MakeButton("Reset", reset, "Reset " + title);
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
            }
            row.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            stack.Children.Add(row);
        }
        void Check(string label, bool initial, Action<bool> apply)
        {
            var check = new CheckBox { Content = label, IsChecked = initial };
            check.Click += (_, _) => { apply(check.IsChecked == true); Changed(); };
            stack.Children.Add(check);
        }
        void Choice(string label, string[] values, string selected, Action<string> apply)
        {
            stack.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 5, 0, 3) });
            var combo = new ComboBox { ItemsSource = values, SelectedItem = selected, MinHeight = 30 };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is string value) { apply(value); Changed(); }
            };
            stack.Children.Add(combo);
        }
        void Number(string label, int initial, int minimum, int maximum, Action<int> apply) =>
            TextSetting(label, initial.ToString(), input =>
            {
                if (!int.TryParse(input, out int number) || number < minimum || number > maximum) return false;
                apply(number);
                return true;
            });
        void TextSetting(string label, string initial, Func<string, bool> apply)
        {
            stack.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 5, 0, 3) });
            var row = new DockPanel();
            var input = new TextBox { Text = initial, MinHeight = 31 };
            System.Windows.Automation.AutomationProperties.SetName(input, label);
            void Apply()
            {
                if (apply(input.Text.Trim()))
                {
                    window.Resources["Accent"] = FindResource("Accent");
                    input.SetResourceReference(TextBox.BorderBrushProperty, "Accent");
                    input.ToolTip = "Applied";
                    Changed();
                }
                else input.ToolTip = "Enter a valid value.";
            }
            var button = MakeButton("Apply", Apply);
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            row.Children.Add(input);
            input.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Apply(); };
            stack.Children.Add(row);
        }
        void ImageSetting(string label, string path, Action<string> apply)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var clear = MakeButton("Clear", () => { apply(""); ApplyAppearance(); Changed(); Render(); }, "Clear " + label);
            DockPanel.SetDock(clear, Dock.Right);
            row.Children.Add(clear);
            var browse = MakeButton("Browse", () =>
            {
                var dialog = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp" };
                if (dialog.ShowDialog(window) != true) return;
                apply(dialog.FileName); ApplyAppearance(); Changed(); Render();
            }, "Choose " + label);
            DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(browse);
            row.Children.Add(new TextBlock { Text = path.Length == 0 ? label : label + " · " + Path.GetFileName(path),
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            stack.Children.Add(row);
        }

        search.TextChanged += (_, _) => Render();
        navigation.SelectionChanged += (_, _) =>
        {
            if (search.Text.Length > 0) search.Clear();
            else Render();
            scroll.ScrollToTop();
        };
        Render();
        window.Show();
    }

    private static bool IsWebUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http";
}
