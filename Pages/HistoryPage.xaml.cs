using System;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using OcTubeDownloader.Models;
using OcTubeDownloader.Services;

namespace OcTubeDownloader.Pages;

public partial class HistoryPage : Page
{
    public event Action<string>? RedownloadRequested;

    public HistoryPage()
    {
        InitializeComponent();
        AppDataService.History.CollectionChanged += History_CollectionChanged;
        RefreshList();
    }

    private void History_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => RefreshList();

    private void RefreshList()
    {
        string q = TxtSearch?.Text?.Trim() ?? "";
        var items = string.IsNullOrEmpty(q)
            ? AppDataService.History.ToList()
            : AppDataService.History.Where(h =>
                h.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                h.Channel.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        ListHistory.ItemsSource = items;
        TxtEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtSearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtSearch.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        RefreshList();
    }

    private void BtnOpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: DownloadHistoryItem item })
            NotificationService.OpenFile(item.FilePath);
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: DownloadHistoryItem item })
            NotificationService.OpenFolderAndSelect(item.FilePath);
    }

    private void BtnRedownload_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: DownloadHistoryItem item } &&
            !string.IsNullOrWhiteSpace(item.Url))
        {
            RedownloadRequested?.Invoke(item.Url);
        }
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: DownloadHistoryItem item })
            AppDataService.RemoveHistoryItem(item);
    }

    private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (AppDataService.History.Count == 0) return;
        if (System.Windows.MessageBox.Show("Clear all download history?", "Confirm",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            AppDataService.ClearHistory();
        }
    }
}
