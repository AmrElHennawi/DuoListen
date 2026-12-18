using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace DuoListenSetup;

public partial class MainWindow : Window
{
    private string _dir;
    private readonly string? _existing;

    public MainWindow()
    {
        InitializeComponent();
        _existing = Installer.ExistingInstall();
        _dir = _existing ?? Installer.DefaultDirectory;
        DirText.Text = _dir;

        if (_existing is not null)
        {
            InstallButton.Content = "Update";
            UninstallButton.Visibility = Visibility.Visible;
            Subtitle.Text = "Already installed · this will update it to version " + Installer.Version;
        }
        else
        {
            Subtitle.Text = "One movie, everyone's headphones · version " + Installer.Version;
        }
        // DuoListen ships with its own .NET runtime, so nothing else needs to be installed.
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose where to install DuoListen", InitialDirectory = Path.GetDirectoryName(_dir) };
        if (dialog.ShowDialog(this) != true) return;
        _dir = Path.GetFileName(dialog.FolderName).Equals("DuoListen", StringComparison.OrdinalIgnoreCase)
            ? dialog.FolderName
            : Path.Combine(dialog.FolderName, "DuoListen");
        DirText.Text = _dir;
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        OptionsPage.Visibility = Visibility.Collapsed;
        ProgressPage.Visibility = Visibility.Visible;
        ProgressTitle.Text = _existing is null ? "Installing DuoListen…" : "Updating DuoListen…";

        var options = new InstallOptions(_dir, DesktopBox.IsChecked == true, StartMenuBox.IsChecked == true, Register: true);
        var progress = new Progress<double>(v => Bar.Value = v);
        try
        {
            await Task.Run(() => Installer.Install(options, progress));
            await Task.Delay(250);
            ProgressPage.Visibility = Visibility.Collapsed;
            DonePage.Visibility = Visibility.Visible;
            if (_existing is not null) DoneTitle.Text = "DuoListen is up to date";
            if (LaunchBox.IsChecked == true)
            {
                Installer.Launch(_dir);
                Close();
            }
        }
        catch (Exception ex)
        {
            ProgressPage.Visibility = Visibility.Collapsed;
            DonePage.Visibility = Visibility.Visible;
            OpenButton.Visibility = Visibility.Collapsed;
            DoneGlyph.Text = "";
            DoneGlyph.Foreground = (System.Windows.Media.Brush)FindResource("WarningBrush");
            DoneTitle.Text = "Setup couldn't finish";
            DoneText.Text = ex is UnauthorizedAccessException
                ? "Windows didn't allow writing to that folder. Run setup again and keep the suggested location."
                : ex.Message;
        }
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (_existing is null) return;
        if (MessageBox.Show(this, "Remove DuoListen from this PC? Your settings are kept.", "DuoListen Setup",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var script = Path.Combine(_existing, "uninstall.cmd");
        if (File.Exists(script))
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"\"{script}\"\"") { UseShellExecute = false, CreateNoWindow = true });
        Close();
    }

    private void GetRuntime_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://dotnet.microsoft.com/download/dotnet/10.0") { UseShellExecute = true });

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try { Installer.Launch(_dir); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "DuoListen Setup"); return; }
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
