using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;

namespace DuoListen;

public partial class App : Application
{
    // One DuoListen at a time: two copies would fight over the speakers' volume and the default device.
    private static Mutex? _single;

    public App()
    {
        DispatcherUnhandledException += OnUnhandled;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        _single = new Mutex(true, @"Local\DuoListen.SingleInstance", out bool first);
        if (!first)
        {
            BringExistingToFront();
            Environment.Exit(0);
        }
        base.OnStartup(e);
    }

    private static void BringExistingToFront()
    {
        int me = Environment.ProcessId;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("DuoListen"))
        {
            if (p.Id == me || p.MainWindowHandle == IntPtr.Zero) continue;
            ShowWindow(p.MainWindowHandle, 9 /* SW_RESTORE */);
            SetForegroundWindow(p.MainWindowHandle);
            break;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Keep the app (and everyone's audio) alive; just tell the user.
        MessageBox.Show(e.Exception.Message, "DuoListen", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class EmptyToCollapsedConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>How many device cards fit side by side.</summary>
public sealed class WidthToColumnsConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value is double w && w > 0 ? Math.Max(1, (int)(w / 310)) : 1;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
