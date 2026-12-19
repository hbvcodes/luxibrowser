using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace Luxi;

internal sealed class ExternalLaunch : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private static string Name => "Luxi.Open." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(BrowserStore.Root)));

    internal static bool Forward(string target)
    {
        try
        {
            using var stream = new NamedPipeClientStream(".", Name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            stream.Connect(350);
            var bytes = Encoding.UTF8.GetBytes(target);
            if (bytes.Length >= 65536) return false;
            stream.Write(bytes);
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
    }

    internal Task Listen(BrowserWindow window) => Task.Run(async () =>
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var stream = new NamedPipeServerStream(Name, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await stream.WaitForConnectionAsync(stop.Token);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                timeout.CancelAfter(2500);
                using var data = new MemoryStream();
                byte[] buffer = new byte[4096];
                while (data.Length < 65536)
                {
                    int count = await stream.ReadAsync(buffer, timeout.Token);
                    if (count == 0) break;
                    data.Write(buffer,0,count);
                }
                if (data.Length >= 65536) continue;
                string arg = Encoding.UTF8.GetString(data.ToArray());
                if (arg == "") await window.Dispatcher.InvokeAsync(() => window.ActivateExternal(null));
                else if (DefaultBrowser.Target(arg) is { } url) await window.Dispatcher.InvokeAsync(() => window.ActivateExternal(url));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
            { if (!stop.IsCancellationRequested) await Task.Delay(300); }
        }
    });

    public void Dispose() => stop.Cancel();
}

public partial class BrowserWindow
{
    internal void ActivateExternal(string? url)
    {
        if (closing) return;
        RestoreBrowser();
        if (url != null) OpenExternal(url);
    }
}
