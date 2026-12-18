using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Luxi;

public partial class BrowserWindow
{
    private readonly HashSet<string> notificationOrigins = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Window> desktopNotices = new();
    private readonly Dictionary<string, long> permissionRevision = new();
    private bool quitRequested;
    private EventWaitHandle? wake;
    private RegisteredWaitHandle? wakeListener;
    private HwndSource? traySource;
    private const int TrayMessage = 0x8000 + 72;
    private static readonly uint ExplorerStarted = RegisterWindowMessage("TaskbarCreated");
    private static string WakeName => @"Local\Luxi.Show." + Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(BrowserStore.Root)));

    private bool ReceivesNotifications(BrowserTab tab) => !isPrivate && tab.View != null &&
        notificationOrigins.Contains(SiteOrigin(tab.Data.Url));

    private void SetNotificationOrigin(string origin, bool enabled)
    {
        if (isPrivate) return;
        permissionRevision[origin] = permissionRevision.GetValueOrDefault(origin) + 1;
        if (enabled)
        {
            notificationOrigins.Add(origin);
            foreach (var tab in tabs.Where(t => t.State == ViewState.Suspended && SiteOrigin(t.Data.Url) == origin))
                _ = EnsureView(tab);
        }
        else
        {
            notificationOrigins.Remove(origin);
            foreach (var id in notices.Where(p => p.Value.Origin == origin).Select(p => p.Key).ToArray())
                EndNotice(id);
        }
    }

    private async Task RefreshNotificationPermission(BrowserTab tab, CoreWebView2 core)
    {
        if (isPrivate || closing) return;
        var origin = SiteOrigin(tab.Data.Url);
        var revision = permissionRevision.GetValueOrDefault(origin);
        try
        {
            var settings = await core.Profile.GetNonDefaultPermissionSettingsAsync();
            if (closing || revision != permissionRevision.GetValueOrDefault(origin) || tab.View?.CoreWebView2 != core || SiteOrigin(tab.Data.Url) != origin) return;
            bool allowed = settings.Any(s => s.PermissionKind == CoreWebView2PermissionKind.Notifications &&
                s.PermissionState == CoreWebView2PermissionState.Allow && SiteOrigin(s.PermissionOrigin) == origin);
            if (allowed) notificationOrigins.Add(origin);
            else notificationOrigins.Remove(origin);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
    }

    internal static bool WakeTrayWindow()
    {
        if (!EventWaitHandle.TryOpenExisting(WakeName, out var signal)) return false;
        using (signal) return signal.Set();
    }

    private bool TryCloseToTray()
    {
        if (isPrivate || quitRequested || !IsVisible || !preferences.BackgroundNotifications ||
            Application.Current is App { PendingUpdate: not null } || !tabs.Any(ReceivesNotifications)) return false;
        var handle = new WindowInteropHelper(this).Handle;
        traySource = HwndSource.FromHwnd(handle);
        if (traySource == null || !UpdateTray(0)) { traySource = null; return false; }
        traySource.AddHook(TrayHook);
        wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName);
        wakeListener = ThreadPool.RegisterWaitForSingleObject(wake,
            (_, _) => Dispatcher.BeginInvoke(new Action(RestoreBrowser)), null, Timeout.Infinite, false);
        CloseExtensionPopup();
        if (requestingTab != null) CancelSitePrompt(requestingTab);
        Hide();
        MoveNoticesToDesktop();
        _ = Save();
        return true;
    }

    private void RemoveTray()
    {
        wakeListener?.Unregister(null);
        wakeListener = null;
        wake?.Dispose();
        wake = null;
        if (traySource == null) return;
        UpdateTray(2);
        traySource.RemoveHook(TrayHook);
        traySource = null;
    }

    private void RestoreBrowser()
    {
        if (closing) return;
        RemoveTray();
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
        Activate();
    }

    private IntPtr TrayHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == ExplorerStarted && ExplorerStarted != 0 && !UpdateTray(0))
            Dispatcher.BeginInvoke(new Action(RestoreBrowser));
        if (message != TrayMessage) return IntPtr.Zero;
        handled = true;
        if ((int)lParam == 0x202) Dispatcher.BeginInvoke(new Action(RestoreBrowser));
        if ((int)lParam == 0x205)
        {
            SetForegroundWindow(hwnd);
            var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
            menu.Items.Add(Item("Open Luxi", RestoreBrowser));
            menu.Items.Add(Item("Quit Luxi", () => { quitRequested = true; Close(); }));
            menu.IsOpen = true;
        }
        return IntPtr.Zero;
    }

    // NOTIFYICONDATAW v1 uses a 64-character tooltip and no balloon fields.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TrayData
    {
        public int Size;
        public IntPtr Handle;
        public int Id, Flags, Callback;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Tip;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int operation, ref TrayData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    private bool UpdateTray(int operation)
    {
        var handle = traySource!.Handle;
        var data = new TrayData
        {
            Size = Marshal.SizeOf<TrayData>(), Handle = handle, Id = 1, Flags = 7, Callback = TrayMessage,
            Icon = SendMessage(handle, 0x7F, IntPtr.Zero, IntPtr.Zero), Tip = "Luxi · Listening for notifications"
        };
        return Shell_NotifyIcon(operation, ref data);
    }

    private void PositionDesktopNotices()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom - 16;
        foreach (var card in desktopNotices.Values.Reverse())
        {
            card.Left = area.Right - card.Width - 16;
            card.Top = bottom - card.Height;
            bottom = card.Top - 10;
        }
    }

    private void MoveNoticesToDesktop()
    {
        if (isPrivate || closing) return;
        foreach (var (id, item) in notices.ToArray())
        {
            if (desktopNotices.ContainsKey(id)) continue;
            try
            {
                ShowDesktopNotice(id, item.Origin, item.Notice.Title, item.Notice.Body, item.Notice.RequiresInteraction);
                SendChrome(new { type = "notice", id, remove = true });
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { EndNotice(id); }
        }
    }

    private void ShowDesktopNotice(int id, string origin, string title, string body, bool sticky)
    {
        var panel = new DockPanel();
        var frame = new Border { Child = panel, Padding = new Thickness(8) };
        StyleGlass(frame);
        var card = new Window
        {
            Title = "Luxi notification", Width = 356, Height = 144, Content = frame,
            Background = Brushes.Transparent, AllowsTransparency = true, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true
        };
        var dismiss = IconButton("\uE711", "Dismiss notification", () => EndNotice(id));
        dismiss.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(dismiss, Dock.Right);
        panel.Children.Add(dismiss);
        var lines = new StackPanel();
        lines.Children.Add(new TextBlock { Text = "Luxi   /   " + origin, FontSize = 12, Opacity = .8,
            TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = origin });
        lines.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 8, 0, 4), TextTrimming = TextTrimming.CharacterEllipsis });
        lines.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, MaxHeight = 50,
            TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13, Opacity = .9 });
        var open = MakeButton("", () => EndNotice(id, true));
        open.Background = Brushes.Transparent;
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Content = lines;
        panel.Children.Add(open);
        desktopNotices[id] = card;
        PositionDesktopNotices();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        timer.Tick += (_, _) => { if (!card.IsMouseOver && !card.IsKeyboardFocusWithin) EndNotice(id); };
        card.Closed += (_, _) =>
        {
            timer.Stop();
            if (desktopNotices.Remove(id)) EndNotice(id);
        };
        card.Show();
        if (!sticky) timer.Start();
    }
}
