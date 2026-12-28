using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OcTubeDownloader.Pages;
using OcTubeDownloader.Services;
using OcTubeDownloader.Sources;

namespace OcTubeDownloader;

public partial class MainWindow : Window
{
    private readonly DownloaderPage _downloaderPage;
    private readonly QueuePage _queuePage;
    private readonly HistoryPage _historyPage;
    private readonly SettingsPage _settingsPage;
    private readonly AppInfoPage _appInfoPage;

    private string _lastClipboardUrl = "";

    private static readonly Color _iconActive    = Color.FromRgb(0x1A, 0x05, 0x05);
    private static readonly Color _iconInactive  = Colors.Transparent;
    private static readonly Color _labelActive   = Color.FromRgb(0xFF, 0x20, 0x20);
    private static readonly Color _labelInactive = Color.FromRgb(0x66, 0x66, 0x66);
    private static readonly Color _strokeActive  = Color.FromRgb(0xFF, 0x20, 0x20);
    private static readonly Color _strokeInactive= Color.FromRgb(0x55, 0x55, 0x55);

    public MainWindow()
    {
        InitializeComponent();
        AppName.Text = "OcTubeDownloader";

        _downloaderPage = new DownloaderPage();
        _queuePage      = new QueuePage();
        _historyPage    = new HistoryPage();
        _settingsPage   = new SettingsPage();
        _appInfoPage    = new AppInfoPage();

        _settingsPage.SettingsSaved += () =>
        {
            _downloaderPage.ApplySettingsDefaults();
            _queuePage.RefreshParallelLabel();
            DownloadQueueService.PumpQueue();
        };
        _downloaderPage.NavigateToQueueRequested += () => NavigateTo(NavPage.Queue);
        _historyPage.RedownloadRequested += url =>
        {
            NavigateTo(NavPage.Downloader);
            _downloaderPage.LoadUrl(url, autoAnalyze: true);
        };

        DownloadQueueService.QueueUpdated += UpdateQueueBadge;
        NotificationService.Initialize(this);

        Activated += MainWindow_Activated;
        Closing   += MainWindow_Closing;

        UpdateQueueBadge();
        NavigateTo(NavPage.Downloader);
    }

    private enum NavPage { Downloader, Queue, History, Settings, AppInfo }

    private void BtnNavDownloader_Click(object sender, RoutedEventArgs e) => NavigateTo(NavPage.Downloader);
    private void BtnNavQueue_Click(object sender, RoutedEventArgs e)      => NavigateTo(NavPage.Queue);
    private void BtnNavHistory_Click(object sender, RoutedEventArgs e)    => NavigateTo(NavPage.History);
    private void BtnNavSettings_Click(object sender, RoutedEventArgs e)   => NavigateTo(NavPage.Settings);
    private void BtnNavAppInfo_Click(object sender, RoutedEventArgs e)    => NavigateTo(NavPage.AppInfo);

    private void NavigateTo(NavPage page)
    {
        Page target = page switch
        {
            NavPage.Downloader => _downloaderPage,
            NavPage.Queue      => _queuePage,
            NavPage.History    => _historyPage,
            NavPage.Settings   => _settingsPage,
            NavPage.AppInfo    => _appInfoPage,
            _                  => _downloaderPage
        };

        MainFrame.Navigate(target);
        SetNavState(page);
    }

    private void SetNavState(NavPage active)
    {
        SetItemState(IconBgDownloader, IconDownloader, LabelDownloader, active == NavPage.Downloader);
        SetItemState(IconBgQueue,      IconQueue,      LabelQueue,      active == NavPage.Queue);
        SetItemState(IconBgHistory,    IconHistory,    LabelHistory,    active == NavPage.History);
        SetItemState(IconBgSettings,   IconSettings,   LabelSettings,   active == NavPage.Settings);
        SetItemState(IconBgAppInfo,    IconAppInfo,    LabelAppInfo,    active == NavPage.AppInfo);
    }

    private static void SetItemState(Border bg, System.Windows.Shapes.Path icon, TextBlock label, bool active)
    {
        bg.Background    = new SolidColorBrush(active ? _iconActive : _iconInactive);
        icon.Stroke      = new SolidColorBrush(active ? _strokeActive : _strokeInactive);
        label.Foreground = new SolidColorBrush(active ? _labelActive : _labelInactive);
        label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void UpdateQueueBadge()
    {
        Dispatcher.Invoke(() =>
        {
            int count = DownloadQueueService.PendingCount;
            if (count > 0)
            {
                TxtQueueBadge.Text = count.ToString();
                QueueBadge.Visibility = Visibility.Visible;
            }
            else
            {
                QueueBadge.Visibility = Visibility.Collapsed;
            }
        });
    }

    private void MainWindow_Activated(object? sender, EventArgs e)
    {
        if (!AppDataService.Settings.AutoDetectClipboard) return;
        try
        {
            if (!Clipboard.ContainsText()) return;
            string text = Clipboard.GetText().Trim();
            if (text == _lastClipboardUrl) return;

            if (MediaSourceRegistry.IsSupportedUrl(text))
            {
                _lastClipboardUrl = text;
                _downloaderPage.LoadUrl(text, autoAnalyze: false);
            }
        }
        catch { /* ignore clipboard access errors */ }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!NotificationService.IsExiting && AppDataService.Settings.MinimizeToTray)
        {
            e.Cancel = true;
            NotificationService.MinimizeToTray();
        }
        else if (!NotificationService.IsExiting)
        {
            DownloadQueueService.PauseAllOnExit();
            NotificationService.Dispose();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (AppDataService.Settings.MinimizeToTray)
            NotificationService.MinimizeToTray();
        else
            NotificationService.ExitApp();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;
}
