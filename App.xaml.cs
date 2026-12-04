using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace Luxi;

public partial class App : Application
{
    private Mutex? running;
    internal string? UpdateInstaller { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        running = new Mutex(false, "LuxiBrowser.Running.E076C3AC");
        if (SystemParameters.HighContrast)
        {
            Resources["Surface"] = SystemColors.WindowBrush;
            Resources["Control"] = SystemColors.ControlBrush;
            Resources["Ink"] = SystemColors.WindowTextBrush;
            Resources["Muted"] = SystemColors.WindowTextBrush;
            Resources["Accent"] = SystemColors.HighlightBrush;
            Resources["Field"] = SystemColors.WindowBrush;
            Resources["Line"] = SystemColors.WindowTextBrush;
            Resources["Hover"] = SystemColors.ControlBrush;
            Resources["Selected"] = SystemColors.ControlBrush;
        }
        var window = new BrowserWindow(false);
        window.Show();
        if (e.Args.Length == 1 && Uri.TryCreate(e.Args[0], UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https")
            window.OpenExternal(uri.AbsoluteUri);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        running?.Dispose();
        if (UpdateInstaller is { } installer)
        {
            try { Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true }); }
            catch (Win32Exception ex)
            {
                MessageBox.Show("Luxi could not open the update installer. " + ex.Message, "Luxi updates",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        base.OnExit(e);
    }
}
