using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Luxi;

public partial class App : Application
{
    private Mutex? running;
    private readonly ExternalLaunch launches = new();
    private const string UpdatingMutex = "LuxiBrowser.Updating.E076C3AC";
    internal ReleaseUpdates.StagedUpdate? PendingUpdate { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (Mutex.TryOpenExisting(UpdatingMutex, out var updater))
        {
            updater.Dispose();
            MessageBox.Show("Luxi is applying an update. It will reopen when the update is ready.", "Luxi updates");
            Shutdown();
            return;
        }
        string? target = e.Args.Length == 1 ? DefaultBrowser.Target(e.Args[0]) : null;
        running = new Mutex(false, "LuxiBrowser.Running.E076C3AC", out bool first);
        if ((!first && ExternalLaunch.Forward(target ?? "")) || (target == null && BrowserWindow.WakeTrayWindow()))
        {
            Shutdown();
            return;
        }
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
        if (Environment.GetEnvironmentVariable("LUXI_DATA_DIR") == null && Directory.EnumerateFiles(AppContext.BaseDirectory, "unins*.exe").Any())
            DefaultBrowser.Register();
        var window = new BrowserWindow(false);
        window.Show();
        if (target != null) window.OpenExternal(target);
        _ = launches.Listen(window);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        launches.Dispose();
        running?.Dispose();
        if (PendingUpdate is { } patch)
        {
            try { StartUpdateHelper(patch); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
            {
                MessageBox.Show("Luxi could not start the in-place update. " + ex.Message, "Luxi updates",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        base.OnExit(e);
    }

    private static void StartUpdateHelper(ReleaseUpdates.StagedUpdate patch)
    {
        string folder = Path.GetDirectoryName(patch.Package)!;
        string script = Path.Combine(folder, "Apply-LuxiUpdate.ps1");
        using (var source = typeof(App).Assembly.GetManifestResourceStream("Luxi.ApplyUpdate.ps1")
            ?? throw new IOException("The in-place update helper is missing."))
        using (var destination = File.Create(script))
            source.CopyTo(destination);

        string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(powershell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = folder
        };
        // Windows PowerShell must resolve its own modules if Luxi was launched by PowerShell 7.
        start.Environment.Remove("PSModulePath");
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
            "-File", script, "-Bundle", patch.Package, "-Sha256", patch.Sha256,
            "-Version", patch.Version.ToString(3), "-InstallDirectory", AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) })
            start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }
}
