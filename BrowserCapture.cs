using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Luxi;

public partial class BrowserWindow
{
    // Limit both the native capture and the editor to one image per window.
    private const int CaptureMaxPixels = 16 * 1024 * 1024;
    private sealed record CaptureSession(BrowserTab Tab, int Width, int Height, CoreWebView2SharedBuffer Buffer)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public bool Ready { get; set; }
        public bool Exporting { get; set; }
    }

    private CaptureSession? capture;
    private bool capturing;
    private bool CaptureActive => capture is not null;

    private static bool FitsCapture(double width, double height) =>
        width is >= 1 and <= 8192 && height is >= 1 and <= 8192 && width * height <= CaptureMaxPixels;

    private async void CapturePage()
    {
        if (capturing || CaptureActive || closing || !chromeReady || promptFrame is not null) return;
        if (focused is not { View.CoreWebView2: { } page, State: ViewState.Live } tab ||
            !Uri.TryCreate(tab.Data.Url, UriKind.Absolute, out var location) || location.Scheme is not ("http" or "https"))
        {
            status.Text = "Open a webpage to capture its visible area.";
            return;
        }
        capturing = true;
        try
        {
            CloseExtensionPopup();
            CloseChromePanel();
            var view = tab.View;
            string source = page.Source;
            // Give a just-dismissed command palette time to uncover the page.
            for (int i = 0; i < 10 && chromeCovered && !closing; ++i) await Task.Delay(25);
            if (closing || tab != focused || tab.View != view || page.Source != source) return;
            if (!view.IsVisible || chromeCovered)
            {
                status.Text = "Return to the webpage to take a capture.";
                return;
            }
            var dpi = VisualTreeHelper.GetDpi(view);
            if (!FitsCapture(view.ActualWidth * dpi.DpiScaleX, view.ActualHeight * dpi.DpiScaleY))
            {
                status.Text = "Reduce the window size to capture this page.";
                return;
            }

            using var png = new MemoryStream();
            await page.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, png)
                .WaitAsync(TimeSpan.FromSeconds(10));
            if (closing || tab != focused || tab.View != view || page.Source != source || !view.IsVisible ||
                promptFrame is not null || chromeView?.CoreWebView2 is not { Source: ChromeAddress } shellCore) return;

            var data = png.GetBuffer();
            if (png.Length is < 33 or > CaptureMaxPixels * 4 ||
                BinaryPrimitives.ReadUInt64BigEndian(data) != 0x89504E470D0A1A0AUL ||
                !data.AsSpan(12, 4).SequenceEqual("IHDR"u8)) throw new InvalidDataException();
            int width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16, 4));
            int height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20, 4));
            if (!FitsCapture(width, height)) throw new InvalidDataException();

            // The page never receives this buffer. The trusted local shell first reads the
            // PNG and later replaces it with just the flattened, cropped RGBA pixels.
            var buffer = shellCore.Environment.CreateSharedBuffer((ulong)Math.Max(png.Length, width * height * 4));
            var session = capture = new CaptureSession(tab, width, height, buffer);
            Closed += OnCaptureWindowClosed;
            using (var stream = buffer.OpenStream()) stream.Write(data, 0, (int)png.Length);
            chromeView.Focus();
            shellCore.PostSharedBufferToScript(buffer, CoreWebView2SharedBufferAccess.ReadWrite,
                JsonSerializer.Serialize(new
                {
                    type = "luxi-capture", id = session.Id, tab = tab.InstanceId,
                    width, height, bytes = png.Length, privateWindow = isPrivate
                }));
            _ = CheckCaptureReady(session.Id);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!closing) FinishCapture("Could not capture this page. Try again after it loads.");
        }
        finally { capturing = false; }
    }

    private async Task CheckCaptureReady(Guid id)
    {
        await Task.Delay(TimeSpan.FromSeconds(12));
        if (capture is { Ready: false } session && session.Id == id)
            FinishCapture("Capture preview timed out. Try again.");
    }

    private void OnCaptureWindowClosed(object? sender, EventArgs e) => FinishCapture();

    private void FinishCapture(string? message = null)
    {
        Closed -= OnCaptureWindowClosed;
        var session = capture;
        capture = null;
        session?.Buffer.Dispose();
        if (closing) return;
        if (message is not null) status.Text = message;
        if (session is not null) SendChrome(new { type = "capture-dismiss", id = session.Id });
    }

    private bool HandleCaptureCommand(string? command, JsonElement value)
    {
        if (command == "capture-page") { CapturePage(); return true; }
        if (command is not ("capture-ready" or "capture-close" or "capture-error" or "capture-export")) return false;
        if (capture is not { } session || session.Exporting || value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("id", out var key) || key.ValueKind != JsonValueKind.String ||
            !key.TryGetGuid(out var id) || id != session.Id) return true;
        if (command == "capture-close") FinishCapture();
        else if (command == "capture-error") FinishCapture("Could not open the capture editor.");
        else if (session.Tab != focused || !tabs.Contains(session.Tab)) FinishCapture("Capture closed after switching tabs.");
        else if (command == "capture-ready") session.Ready = true;
        else if (session.Ready && value.TryGetProperty("mode", out var mode) && mode.ValueKind == JsonValueKind.String &&
            mode.GetString() is "copy" or "save" && value.TryGetProperty("width", out var w) &&
            value.TryGetProperty("height", out var h) && w.ValueKind == JsonValueKind.Number &&
            h.ValueKind == JsonValueKind.Number && w.TryGetInt32(out int width) && h.TryGetInt32(out int height) &&
            width > 0 && width <= session.Width && height > 0 && height <= session.Height)
            ExportCapture(session, width, height, mode.GetString() == "copy");
        else FinishCapture("The capture was invalid.");
        return true;
    }

    private async void ExportCapture(CaptureSession session, int width, int height, bool copy)
    {
        session.Exporting = true;
        string? error = null;
        try
        {
            string? path = null;
            if (!copy)
            {
                var save = new SaveFileDialog
                {
                    Title = "Save capture", DefaultExt = ".png", Filter = "PNG image (*.png)|*.png",
                    AddExtension = true, OverwritePrompt = true, AddToRecent = !isPrivate,
                    FileName = $"Luxi capture {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png"
                };
                if (save.ShowDialog(this) != true) return;
                path = save.FileName;
                if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                    Path.GetFileName(path).Contains(':'))
                {
                    error = "Choose a file ending in .png";
                    return;
                }
            }
            if (closing || session != capture || session.Tab != focused) return;
            var pixels = new byte[checked(width * height * 4)];
            using (var source = session.Buffer.OpenStream()) source.ReadExactly(pixels);
            var image = await Task.Run(() => CaptureBitmap(pixels, width, height));
            if (closing || session != capture || session.Tab != focused) return;
            if (copy) Clipboard.SetImage(image);
            else await Task.Run(() => WriteCapturePng(image, path!));
            if (session == capture) FinishCapture(copy ? "Capture copied to clipboard" : "Capture saved");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            error = copy ? "Clipboard unavailable. Try again." : "Could not save the PNG. Try another location.";
        }
        finally
        {
            if (!closing && session == capture)
            {
                session.Exporting = false;
                SendChrome(new { type = "capture-resume", id = session.Id, error });
            }
        }
    }

    private static BitmapSource CaptureBitmap(byte[] rgba, int width, int height)
    {
        // Build the output from pixels only. Never accept a file, filename or metadata from script.
        for (int i = 0; i < rgba.Length; i += 4)
        {
            (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
            rgba[i + 3] = 255;
        }
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, rgba, width * 4);
        image.Freeze();
        return image;
    }

    private static void WriteCapturePng(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        bool overwrite = File.Exists(path);
        bool created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                encoder.Save(stream);
            }
            File.Move(temporary, path, overwrite);
            created = false;
        }
        finally { if (created) File.Delete(temporary); }
    }
}
