using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;

namespace OcTubeDownloader.Services;

public static class NotificationService
{
    private static NotifyIcon? _trayIcon;
    private static Window? _mainWindow;
    private static bool _isExiting;

    public static void Initialize(Window mainWindow)
    {
        _mainWindow = mainWindow;
        if (_trayIcon != null) return;

        Icon? appIcon = null;
        try
        {
            string icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "logo.ico");
            if (File.Exists(icoPath))
                appIcon = new Icon(icoPath);
            else
                appIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? string.Empty);
        }
        catch { /* fallback below */ }

        _trayIcon = new NotifyIcon
        {
            Icon = appIcon ?? SystemIcons.Application,
            Text = "OcTubeDownloader",
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open OcTubeDownloader", null, (_, _) => RestoreWindow());
        menu.Items.Add("-");
        menu.Items.Add("Exit", null, (_, _) => ExitApp());
        _trayIcon.ContextMenuStrip = menu;

        _trayIcon.DoubleClick += (_, _) => RestoreWindow();
    }

    public static bool IsExiting => _isExiting;

    public static void MinimizeToTray()
    {
        if (_mainWindow == null) return;
        _mainWindow.Hide();
        ShowNotification("OcTubeDownloader", "Running in the background. Double-click the tray icon to restore.", ToolTipIcon.Info);
    }

    public static void RestoreWindow()
    {
        if (_mainWindow == null) return;
        _mainWindow.Dispatcher.Invoke(() =>
        {
            _mainWindow.Show();
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        });
    }

    public static void ExitApp()
    {
        _isExiting = true;
        DownloadQueueService.PauseAllOnExit();
        Dispose();
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            System.Windows.Application.Current.Shutdown());
    }

    public static void ShowNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (!AppDataService.Settings.ShowNotifications || _trayIcon == null) return;
        try
        {
            _trayIcon.ShowBalloonTip(3500, title, message, icon);
        }
        catch { /* ignore tray balloon errors */ }
    }

    public static void Dispose()
    {
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }

    public static void OpenFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }

    public static void OpenFolderAndSelect(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{path}\"",
                    UseShellExecute = true
                });
            }
            else if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{path}\"",
                    UseShellExecute = true
                });
            }
        }
        catch { /* ignore */ }
    }
}
