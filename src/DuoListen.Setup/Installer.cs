using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace DuoListenSetup;

public sealed record InstallOptions(string Directory, bool DesktopShortcut, bool StartMenuShortcut, bool Register);

/// <summary>Per-user install: no admin rights, nothing outside the user's profile.</summary>
public static class Installer
{
    public const string AppName = "DuoListen";
    /// <summary>The version being installed, from &lt;Version&gt; in Directory.Build.props.</summary>
    public static readonly string Version =
        typeof(Installer).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DuoListen";

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    private static string StartMenuLink => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    private static string DesktopLink => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

    /// <summary>Where it's installed now, if it is.</summary>
    public static string? ExistingInstall()
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
        return key?.GetValue("InstallLocation") as string is { } dir && File.Exists(Path.Combine(dir, AppName + ".exe")) ? dir : null;
    }

    /// <summary>DuoListen needs the .NET 10 Desktop Runtime.</summary>
    public static bool RuntimeInstalled()
    {
        foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("DOTNET_ROOT") })
        {
            if (string.IsNullOrEmpty(root)) continue;
            var shared = Path.Combine(root, root.EndsWith("dotnet", StringComparison.OrdinalIgnoreCase) ? "" : "dotnet", "shared", "Microsoft.WindowsDesktop.App");
            if (Directory.Exists(shared) && Directory.GetDirectories(shared, "10.*").Length > 0) return true;
        }
        return false;
    }

    public static void Install(InstallOptions o, IProgress<double> progress)
    {
        CloseRunningApp();
        Directory.CreateDirectory(o.Directory);
        string exe = Path.Combine(o.Directory, AppName + ".exe");

        // 1. Copy every file of the app out of this setup file: DuoListen.exe, the .NET runtime's native
        //    pieces next to it, and the USB phone helper in the "scrcpy" folder.
        StopUsbHelper(o.Directory);
        var asm = Assembly.GetExecutingAssembly();
        const string prefix = "payload/";
        var names = asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        if (!names.Contains(prefix + AppName + ".exe"))
            throw new InvalidOperationException("This setup file is damaged (app not found inside).");

        long total = names.Sum(n => { using var st = asm.GetManifestResourceStream(n)!; return st.Length; });
        long done = 0;
        var buffer = new byte[1 << 20];
        foreach (var name in names)
        {
            string rel = name[prefix.Length..].Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            string target = Path.Combine(o.Directory, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            string tmp = target + ".new";
            using (var src = asm.GetManifestResourceStream(name)!)
            using (var file = File.Create(tmp))
            {
                int n;
                while ((n = src.Read(buffer)) > 0)
                {
                    file.Write(buffer, 0, n);
                    done += n;
                    progress.Report(0.88 * done / total);
                }
            }
            File.Move(tmp, target, overwrite: true);
        }

        // 2. Shortcuts.
        if (o.StartMenuShortcut) CreateShortcut(StartMenuLink, exe, o.Directory);
        if (o.DesktopShortcut) CreateShortcut(DesktopLink, exe, o.Directory);
        progress.Report(0.92);

        // 3. "Installed apps" entry + uninstaller.
        string uninstaller = Path.Combine(o.Directory, "uninstall.cmd");
        File.WriteAllText(uninstaller, UninstallScript(o.Directory));
        if (o.Register)
        {
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
            key.SetValue("DisplayName", AppName);
            key.SetValue("DisplayVersion", Version);
            key.SetValue("Publisher", AppName);
            key.SetValue("DisplayIcon", exe + ",0");
            key.SetValue("InstallLocation", o.Directory);
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            key.SetValue("UninstallString", $"cmd.exe /c \"\"{uninstaller}\"\"");
            key.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        progress.Report(1);
    }

    public static void Launch(string directory) =>
        Process.Start(new ProcessStartInfo(Path.Combine(directory, AppName + ".exe")) { UseShellExecute = true, WorkingDirectory = directory });

    private static void CloseRunningApp()
    {
        foreach (var p in Process.GetProcessesByName(AppName))
        {
            try
            {
                // Ask nicely first so it un-mutes the speakers and restores the default device.
                if (p.CloseMainWindow() && p.WaitForExit(5000)) continue;
                p.Kill();
                p.WaitForExit(3000);
            }
            catch { }
        }
    }

    /// <summary>adb keeps a background server running; stop ours so its files can be replaced.</summary>
    private static void StopUsbHelper(string dir)
    {
        string folder = Path.Combine(dir, "scrcpy");
        foreach (var name in new[] { "scrcpy", "adb" })
        foreach (var p in Process.GetProcessesByName(name))
        {
            try
            {
                if (p.MainModule?.FileName?.StartsWith(folder, StringComparison.OrdinalIgnoreCase) == true) { p.Kill(); p.WaitForExit(3000); }
            }
            catch { }
        }
    }

    private static void CreateShortcut(string linkPath, string target, string workingDir)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(linkPath)!);
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic link = shell.CreateShortcut(linkPath);
            link.TargetPath = target;
            link.WorkingDirectory = workingDir;
            link.IconLocation = target + ",0";
            link.Description = "Share your PC's audio to several Bluetooth headphones";
            link.Save();
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
    }

    private static string UninstallScript(string dir) => $"""
        @echo off
        setlocal
        set "APPDIR={dir}"
        echo Uninstalling DuoListen...
        taskkill /im DuoListen.exe >nul 2>&1
        ping -n 3 127.0.0.1 >nul
        taskkill /im DuoListen.exe /f >nul 2>&1
        taskkill /im scrcpy.exe /f >nul 2>&1
        if exist "%APPDIR%\scrcpy\adb.exe" "%APPDIR%\scrcpy\adb.exe" kill-server >nul 2>&1
        del /q "{StartMenuLink}" >nul 2>&1
        del /q "{DesktopLink}" >nul 2>&1
        reg delete "HKCU\{UninstallKey}" /f >nul 2>&1
        echo DuoListen has been removed. Your settings are kept in %APPDATA%\DuoListen.
        cd /d "%TEMP%"
        start "" /min cmd /c "ping -n 3 127.0.0.1 >nul & rd /s /q "%APPDIR%""
        """.ReplaceLineEndings("\r\n");
}
