using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Avalonia.Input;
using EconSoft.Core.Drawing;
using EconSoft.Core.Model;
using EconSoft.Interop;
using EconSoft.Library.Samples;
using EconSoft.Sheets;
using SkiaSharp;

namespace EconSoft.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow(SampleProjects.Parameter2024());
            desktop.MainWindow = window;
            // econsoft --screenshots <dir>: capture every sheet and tab, then exit (used for docs and review).
            var args = desktop.Args ?? [];
            int i = Array.IndexOf(args, "--screenshots");
            if (i >= 0 && i + 1 < args.Length)
                window.Opened += async (_, _) => { await window.CaptureAll(args[i + 1]); desktop.Shutdown(); };
            int k = Array.IndexOf(args, "--editor-shots");
            if (k >= 0 && k + 1 < args.Length)
                window.Opened += async (_, _) => { await window.CaptureEditor(args[k + 1]); desktop.Shutdown(); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

