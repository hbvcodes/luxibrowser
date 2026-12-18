using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Luxi;

public partial class BrowserWindow
{
    private static bool LuxiDialog(Window owner, string message, string title, string? confirm = null)
    {
        var content = new StackPanel();
        var surface = new Border { Child = content, Padding = new Thickness(22) };
        StyleGlass(surface);
        var dialog = new Window
        {
            Owner = owner, Title = "Luxi · " + title, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, WindowStyle = WindowStyle.None, AllowsTransparency = true,
            ResizeMode = ResizeMode.NoResize, Background = Brushes.Transparent, Width = 420,
            SizeToContent = SizeToContent.Height, Content = surface
        };
        content.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new ScrollViewer
        {
            MaxHeight = 260, Margin = new Thickness(0, 14, 0, 20), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }
        });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = MakeButton(confirm == null ? "OK" : "Cancel", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        actions.Children.Add(cancel);
        if (confirm != null) actions.Children.Add(MakeButton(confirm, () => dialog.DialogResult = true));
        content.Children.Add(actions);
        return dialog.ShowDialog() == true;
    }

    private Border? featureDrawer;
    private string? drawerTitle;
    private Action? drawerClosed;
    private bool CanDockDrawer => !fullscreen && ActualWidth >= (preferences.VerticalTabs ? 970 : 670);

    private static void StyleCaption(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            if (SystemParameters.HighContrast) return;
            var handle = new WindowInteropHelper(window).Handle;
            int dark = 1, graphite = 0x070505, ivory = 0xFAFAFA;
            DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(handle, 35, ref graphite, sizeof(int));
            DwmSetWindowAttribute(handle, 36, ref ivory, sizeof(int));
        };
    }

    private static void StyleGlass(Border panel)
    {
        panel.CornerRadius = new CornerRadius(20);
        panel.BorderThickness = new Thickness(1);
        panel.SetResourceReference(Border.BorderBrushProperty, "Line");
        if (SystemParameters.HighContrast)
        {
            panel.SetResourceReference(Border.BackgroundProperty, "Surface");
            return;
        }

        var glass = new LinearGradientBrush(Color.FromArgb(235, 28, 28, 32), Color.FromArgb(236, 13, 13, 16),
            new Point(0, 0), new Point(1, 1));
        glass.Freeze();
        panel.Background = glass;
    }

    private static TextBlock Glyph(string glyph, double size = 15) => new()
    {
        Text = glyph,
        FontFamily = new FontFamily("Segoe MDL2 Assets"),
        FontSize = size,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    private static DockPanel IconLabel(string glyph, string text, double size = 15)
    {
        var row = new DockPanel();
        var icon = Glyph(glyph, size);
        icon.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(icon);
        row.Children.Add(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private static Button IconButton(string glyph, string name, Action action)
    {
        var button = MakeButton(name, action);
        button.Content = Glyph(glyph);
        button.ToolTip = name;
        button.Background = Brushes.Transparent;
        button.MinWidth = 33;
        button.Padding = new Thickness(7, 4, 7, 4);
        return button;
    }

    private static Grid SearchField(TextBox input, string hint, string glyph)
    {
        var field = new Grid();
        input.Padding = new Thickness(34, 5, 10, 5);
        field.Children.Add(input);
        var icon = Glyph(glyph, 13);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.Margin = new Thickness(13, 0, 0, 0);
        icon.IsHitTestVisible = false;
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        field.Children.Add(icon);
        var placeholder = new TextBlock
        {
            Text = hint, Margin = new Thickness(35, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis
        };
        placeholder.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        void Update() => placeholder.Visibility = input.Text.Length == 0 && !input.IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Collapsed;
        input.TextChanged += (_, _) => Update();
        input.IsKeyboardFocusWithinChanged += (_, _) => Update();
        field.Children.Add(placeholder);
        Update();
        return field;
    }

    private Border CreateRail()
    {
        var items = new DockPanel { LastChildFill = false, Margin = new Thickness(4, 5, 4, 5) };
        var rail = new Border { Width = 56, Child = items, Margin = new Thickness(10, 0, 9, 10) };
        StyleGlass(rail);
        void Add(string glyph, string label, Action action, Dock dock = Dock.Top)
        {
            var button = IconButton(glyph, label, action);
            button.Height = 33;
            button.Margin = new Thickness(2, 1, 2, 1);
            DockPanel.SetDock(button, dock);
            items.Children.Add(button);
        }

        Add("\uE81E", "Workspaces", ShowWorkspaces);
        Add("\uE734", "Bookmarks", () => ShowLibrary("Bookmarks"));
        Add("\uE82D", "Reading list", () => ShowLibrary("Reading list"));
        Add("\uE81C", "History · Ctrl+H", () => ShowLibrary("History"));
        Add("\uE896", "Downloads · Ctrl+J", ShowDownloads);
        Add("\uE946", "Help and page map", ShowPageMap, Dock.Bottom);
        if (!isPrivate) Add("\uE713", "Settings", () => ShowSettings(), Dock.Bottom);
        Add("\uE9D9", "Performance · Ctrl+Shift+M", ShowPerformance, Dock.Bottom);
        return rail;
    }

    private bool ShowDrawer(string title, FrameworkElement content, Action? onClose = null)
    {
        bool toggleOff = drawerTitle == title;
        CloseDrawer();
        if (toggleOff) return false;

        var page = new DockPanel();
        var titleRow = new DockPanel { Margin = new Thickness(14, 8, 8, 0) };
        var close = IconButton("\uE711", "Close " + title, CloseDrawer);
        DockPanel.SetDock(close, Dock.Right);
        titleRow.Children.Add(close);
        titleRow.Children.Add(new TextBlock
        {
            Text = title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 16, FontWeight = FontWeights.SemiBold
        });
        DockPanel.SetDock(titleRow, Dock.Top);
        page.Children.Add(titleRow);
        page.Children.Add(content);
        featureDrawer = new Border { Width = Math.Clamp(ActualWidth * .3, 245, 370), Margin = new Thickness(0, 0, 10, 10), Child = page };
        StyleGlass(featureDrawer);
        DockPanel.SetDock(featureDrawer, Dock.Right);
        browserBody.Children.Insert(1, featureDrawer);
        drawerTitle = title;
        drawerClosed = onClose;
        return true;
    }

    private bool ShowFeaturePanel(string title, FrameworkElement content, Action onClose)
    {
        if (CanDockDrawer) return ShowDrawer(title, content, onClose);
        var window = PanelWindow(title, content);
        window.Closed += (_, _) => onClose();
        window.Show();
        return true;
    }

    private void CloseDrawer()
    {
        if (featureDrawer is null) return;
        browserBody.Children.Remove(featureDrawer);
        featureDrawer = null;
        drawerTitle = null;
        drawerClosed?.Invoke();
        drawerClosed = null;
    }

    private static Viewbox LuxiMark(double size)
    {
        var mark = new Grid { Width = 24, Height = 24 };
        var line = new Path
        {
            Data = Geometry.Parse("M7,4 V17 H18"),
            StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        };
        line.SetResourceReference(Shape.StrokeProperty, "Ink");
        mark.Children.Add(line);
        var dot = new Path { Data = new EllipseGeometry(new Point(17.5, 6.5), 2.2, 2.2) };
        dot.SetResourceReference(Shape.FillProperty, "Ink");
        mark.Children.Add(dot);
        return new Viewbox { Child = mark, Width = size, Height = size, Stretch = Stretch.Uniform };
    }

    private static Border MarkTile(double size, double markSize, double corner)
    {
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(corner), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, Child = LuxiMark(markSize)
        };
        tile.SetResourceReference(Border.BackgroundProperty, "Control");
        tile.SetResourceReference(Border.BorderBrushProperty, "Line");
        return tile;
    }

    private static FrameworkElement ShortcutMark(Link link)
    {
        var host = Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) ? uri.IdnHost : "";
        if (host == "learn.microsoft.com" && !SystemParameters.HighContrast)
        {
            var logo = new UniformGrid { Rows = 2, Columns = 2, Width = 20, Height = 20 };
            foreach (string color in new[] { "#F25022", "#7FBA00", "#00A4EF", "#FFB900" })
                logo.Children.Add(new Border { Background = ColorBrush(color), Margin = new Thickness(.6), CornerRadius = new CornerRadius(1) });
            return logo;
        }

        if (host == "www.openstreetmap.org" || host == "openstreetmap.org")
        {
            var pin = Glyph("\uE707", 21);
            if (!SystemParameters.HighContrast) pin.Foreground = ColorBrush("#6EE7B7");
            return pin;
        }

        return new TextBlock
        {
            Text = link.Title.Length > 0 ? link.Title[..1].ToUpperInvariant() : "•", FontSize = 16,
            FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
    }

    private FrameworkElement SpeedDial()
    {
        var canvas = new Grid { ClipToBounds = true };
        canvas.SetResourceReference(Panel.BackgroundProperty, "Field");
        if (dialBrush is not null)
        {
            canvas.Children.Add(new Border { Background = dialBrush });
            canvas.Children.Add(new Border { Background = ColorBrush("#AE101319") });
        }
        else if (!SystemParameters.HighContrast)
        {
            var glow = new RadialGradientBrush
            {
                Center = new Point(.54, .03), GradientOrigin = new Point(.54, .03), RadiusX = .79, RadiusY = .79
            };
            glow.GradientStops.Add(new GradientStop(Color.FromRgb(27, 27, 31), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromRgb(17, 17, 20), .52));
            glow.GradientStops.Add(new GradientStop(Color.FromRgb(13, 13, 15), 1));
            glow.Freeze();
            canvas.Children.Add(new Border { Background = glow });
        }

        var content = new StackPanel { MaxWidth = 768, Margin = new Thickness(16, 32, 16, 32), VerticalAlignment = VerticalAlignment.Center };
        var emblem = MarkTile(64, 32, 22);
        emblem.Margin = new Thickness(0, 0, 0, 11);
        content.Children.Add(emblem);
        content.Children.Add(new TextBlock
        {
            Text = isPrivate ? "Private browsing" : "Luxi Browser", FontSize = 34, FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 29)
        });
        var search = new TextBox { Height = 48, FontSize = 15 };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search the web or enter an address");
        string searchHint = preferences.SearchUrl == Preferences.GoogleSearch ? "Search with Google or enter an address" : "Search the web or enter an address";
        var field = SearchField(search, searchHint, "\uE721");
        field.MaxWidth = 576;
        field.Margin = new Thickness(0, 0, 0, 31);
        var go = IconButton("\uE72A", "Go", () => Navigate(search.Text));
        go.HorizontalAlignment = HorizontalAlignment.Right;
        go.Margin = new Thickness(0, 5, 5, 5);
        go.Width = 38;
        if (!SystemParameters.HighContrast)
        {
            go.Background = Brushes.White;
            ((TextBlock)go.Content).Foreground = Brushes.Black;
            go.Resources["Hover"] = Brushes.Gainsboro;
            go.Resources["Selected"] = Brushes.Silver;
        }
        search.Padding = new Thickness(34, 5, 44, 5);
        field.Children.Add(go);
        search.KeyDown += (_, e) => { if (e.Key == Key.Enter) Navigate(search.Text); };
        content.Children.Add(field);

        if (isPrivate)
        {
            var note = new TextBlock { Text = "Pages you visit here stay out of Luxi’s history and session restore.", TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center };
            note.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            content.Children.Add(note);
        }
        else
        {
            var heading = new DockPanel { Margin = new Thickness(4, 0, 4, 8) };
            var add = MakeButton("+ Add shortcut", AddShortcut);
            DockPanel.SetDock(add, Dock.Right);
            heading.Children.Add(add);
            heading.Children.Add(new TextBlock { Text = "Speed Dial", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(heading);
            var grid = new UniformGrid();
            grid.SizeChanged += (_, e) => grid.Columns = Math.Clamp((int)(e.NewSize.Width / 100), 1, Math.Clamp(preferences.DialColumns, 2, 8));
            Link[] defaults = [new("Wikipedia", "https://www.wikipedia.org/"), new("Microsoft Learn", "https://learn.microsoft.com/"),
                new("GitHub", "https://github.com/"), new("OpenStreetMap", "https://www.openstreetmap.org/")];
            IEnumerable<Link> links = library.Bookmarks.Count == 0 ? defaults : library.Bookmarks.Take(48);
            foreach (var link in links)
            {
                var tile = MakeButton(link.Title, () => Navigate(link.Url), link.Url);
                tile.Height = 110;
                tile.Margin = new Thickness(5);
                tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                tile.SetResourceReference(Button.BorderBrushProperty, "Line");
                var tileContent = new StackPanel();
                var monogram = new Border
                {
                    Child = ShortcutMark(link), Width = 43, Height = 43, CornerRadius = new CornerRadius(14),
                    Margin = new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(1)
                };
                monogram.SetResourceReference(Border.BackgroundProperty, "Selected");
                monogram.SetResourceReference(Border.BorderBrushProperty, "Line");
                tileContent.Children.Add(monogram);
                tileContent.Children.Add(new TextBlock { Text = link.Title, FontSize = 12, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                if (Uri.TryCreate(link.Url, UriKind.Absolute, out var site))
                {
                    var hostname = new TextBlock { Text = site.IdnHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? site.IdnHost[4..] : site.IdnHost,
                        FontSize = 11, FontFamily = new FontFamily("Consolas"), TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    hostname.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                    tileContent.Children.Add(hostname);
                }
                tile.Content = tileContent;
                if (!defaults.Contains(link) || library.Bookmarks.Contains(link))
                {
                    tile.ContextMenu = new ContextMenu();
                    tile.ContextMenu.Items.Add(Item("Move earlier", () => MoveDial(link, -1)));
                    tile.ContextMenu.Items.Add(Item("Move later", () => MoveDial(link, 1)));
                    tile.ContextMenu.Items.Add(Item("Remove shortcut", () => { library.Bookmarks.Remove(link); Changed(); UpdateHost(); }));
                }
                grid.Children.Add(tile);
            }
            content.Children.Add(grid);
        }
        var stage = new Grid();
        stage.Children.Add(content);
        var scroll = new ScrollViewer { Content = stage, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        stage.SetBinding(FrameworkElement.MinHeightProperty, new Binding(nameof(ScrollViewer.ViewportHeight)) { Source = scroll });
        canvas.Children.Add(scroll);
        return canvas;
    }
}
