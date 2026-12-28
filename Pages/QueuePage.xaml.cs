using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using OcTubeDownloader.Models;
using OcTubeDownloader.Services;

namespace OcTubeDownloader.Pages;

public partial class QueuePage : Page
{
    public QueuePage()
    {
        InitializeComponent();
        ListQueue.ItemsSource = DownloadQueueService.Items;
        DownloadQueueService.Items.CollectionChanged += Items_CollectionChanged;
        UpdateEmptyState();
        RefreshParallelLabel();
    }

    public void RefreshParallelLabel()
        => TxtParallelInfo.Text = $"⚡ {AppDataService.Settings.MaxConcurrentDownloads}× PARALLEL";

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => UpdateEmptyState();

    private void UpdateEmptyState()
        => TxtEmpty.Visibility = DownloadQueueService.Items.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    private void BtnStartQueue_Click(object sender, RoutedEventArgs e)
        => DownloadQueueService.PumpQueue();

    private void BtnStopAll_Click(object sender, RoutedEventArgs e)
        => DownloadQueueService.StopAll();

    private void BtnClearFinished_Click(object sender, RoutedEventArgs e)
        => DownloadQueueService.ClearFinished();

    private void BtnMoveTop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.MoveToTop(item);
    }

    private void BtnMoveUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.MoveUp(item);
    }

    private void BtnMoveDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.MoveDown(item);
    }

    private void BtnPauseItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.PauseItem(item);
    }

    private void BtnResumeItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.ResumeItem(item);
    }

    private void BtnRetryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.RetryItem(item);
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            NotificationService.OpenFolderAndSelect(item.OutputPath);
    }

    private void BtnCancelItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.CancelItem(item);
    }

    private void BtnRemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: QueueItem item })
            DownloadQueueService.RemoveItem(item);
    }
}
