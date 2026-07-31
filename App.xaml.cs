using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ChatGPTDesktop;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : global::System.Windows.Application
{
    private const string WaitForExitArgument = "--wait-for-exit";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        WaitForPreviousInstance(e.Args);

        ShutdownMode = ShutdownMode.OnMainWindowClose;

        var windowSettings = WindowSettings.Load();
        var main = new MainWindow(windowSettings);
        MainWindow = main;
        main.Show();
    }

    private static void WaitForPreviousInstance(string[] args)
    {
        try
        {
            int argumentIndex = Array.IndexOf(args, WaitForExitArgument);
            if (argumentIndex < 0 || argumentIndex + 1 >= args.Length) return;
            if (!int.TryParse(args[argumentIndex + 1], out int processId)) return;
            if (processId == Environment.ProcessId) return;

            using var previousProcess = Process.GetProcessById(processId);
            string? previousPath = previousProcess.MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(previousPath) || string.IsNullOrWhiteSpace(Environment.ProcessPath) ||
                !Path.GetFullPath(previousPath).Equals(Path.GetFullPath(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            previousProcess.WaitForExit(TimeSpan.FromSeconds(15));
        }
        catch
        {
            // The previous process has already exited or couldn't be queried; startup can continue.
        }
    }
}
