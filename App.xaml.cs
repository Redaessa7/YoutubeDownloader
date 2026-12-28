using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using OcTubeDownloader.Services;

namespace OcTubeDownloader;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        CheckRequiredBinaries();
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppDataService.LogCrash("UI Unhandled Exception", e.Exception);
        MessageBox.Show(
            $"An unexpected error occurred:\n\n{e.Exception.Message}\n\nDetails were saved to:\n{AppDataService.CrashLogPath}",
            "OcTubeDownloader Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        AppDataService.LogCrash("Domain Unhandled Exception", e.ExceptionObject as Exception);
    }

    private static void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        AppDataService.LogCrash("Unobserved Task Exception", e.Exception);
        e.SetObserved();
    }

    private static void CheckRequiredBinaries()
    {
        var missing = new List<string>();
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "yt-dlp.exe")))
            missing.Add("yt-dlp.exe");
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe")))
            missing.Add("ffmpeg.exe");

        if (missing.Count > 0)
        {
            MessageBox.Show(
                $"Missing required component(s): {string.Join(", ", missing)}\n\n"
                + $"Place them in the application folder:\n{AppContext.BaseDirectory}",
                "Missing Dependencies",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}

