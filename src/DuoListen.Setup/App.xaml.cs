using System.Windows;

namespace DuoListenSetup;

public partial class App : Application
{
    /// <summary>
    /// "DuoListen-Setup.exe --silent [--dir PATH] [--portable]" installs without a window.
    /// --portable skips shortcuts and the Installed-apps entry.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args.Select(a => a.ToLowerInvariant()).ToList();
        if (!args.Contains("--silent"))
        {
            new MainWindow().Show();
            return;
        }

        int dirIndex = args.IndexOf("--dir");
        string dir = dirIndex >= 0 && dirIndex + 1 < e.Args.Length ? e.Args[dirIndex + 1] : Installer.DefaultDirectory;
        bool portable = args.Contains("--portable");
        try
        {
            Installer.Install(new InstallOptions(dir, !portable, !portable, !portable), new Progress<double>());
            Shutdown(0);
        }
        catch
        {
            Shutdown(1);
        }
    }
}
