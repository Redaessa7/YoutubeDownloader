using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace OcTubeDownloader.Models;

public class QueuePlaylistEntry : INotifyPropertyChanged
{
    private string _status = "Pending";
    private string _errorMessage = string.Empty;

    public int Index { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set { if (_errorMessage != value) { _errorMessage = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class QueueItem : INotifyPropertyChanged
{
    private string _status = "Pending";
    private double _progress;
    private double _currentVideoProgress;
    private int _completedVideos;
    private int _currentVideoIndex;
    private string _currentVideoTitle = string.Empty;
    private string _speed = string.Empty;
    private string _eta = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isExpanded;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public bool IsPlaylist { get; set; }
    public bool IsAudioOnly { get; set; }
    public string FormatId { get; set; } = string.Empty;
    public string FormatDisplay { get; set; } = string.Empty;
    public string Container { get; set; } = "mp4";
    public bool AudioHighQuality { get; set; }
    public string OutputPath { get; set; } = string.Empty;
    public string PlaylistItemsArg { get; set; } = string.Empty;
    public int TotalVideos { get; set; } = 1;

    public ObservableCollection<QueuePlaylistEntry> PlaylistEntries { get; set; } = new();

    public string Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsCompleted));
                OnPropertyChanged(nameof(CanRetry));
                OnPropertyChanged(nameof(CanReorder));
                OnPropertyChanged(nameof(CanPause));
                OnPropertyChanged(nameof(CanResume));
                OnPropertyChanged(nameof(CanStop));
            }
        }
    }

    public double Progress
    {
        get => _progress;
        set
        {
            if (Math.Abs(_progress - value) > 0.01)
            {
                _progress = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProgressText));
            }
        }
    }

    public double CurrentVideoProgress
    {
        get => _currentVideoProgress;
        set
        {
            if (Math.Abs(_currentVideoProgress - value) > 0.01)
            {
                _currentVideoProgress = value;
                OnPropertyChanged();
            }
        }
    }

    public int CompletedVideos
    {
        get => _completedVideos;
        set
        {
            if (_completedVideos != value)
            {
                _completedVideos = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PlaylistSummaryText));
            }
        }
    }

    public int CurrentVideoIndex
    {
        get => _currentVideoIndex;
        set
        {
            if (_currentVideoIndex != value)
            {
                _currentVideoIndex = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PlaylistSummaryText));
            }
        }
    }

    public string CurrentVideoTitle
    {
        get => _currentVideoTitle;
        set
        {
            if (_currentVideoTitle != value)
            {
                _currentVideoTitle = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                OnPropertyChanged();
            }
        }
    }

    [JsonIgnore]
    public string ProgressText => $"{Progress:F1}%";

    [JsonIgnore]
    public string PlaylistSummaryText
    {
        get
        {
            if (!IsPlaylist) return string.Empty;
            int remaining = Math.Max(0, TotalVideos - CompletedVideos);
            return $"{CompletedVideos}/{TotalVideos} done · {remaining} left";
        }
    }

    [JsonIgnore]
    public bool IsCompleted => Status == "Completed";
    [JsonIgnore]
    public bool CanRetry => Status is "Failed" or "Cancelled" or "Partial";
    [JsonIgnore]
    public bool CanReorder => Status == "Pending";
    [JsonIgnore]
    public bool CanPause => Status is "Downloading" or "Merging" or "Converting Audio";
    [JsonIgnore]
    public bool CanResume => Status == "Paused";
    [JsonIgnore]
    public bool CanStop => Status is "Pending" or "Downloading" or "Merging" or "Converting Audio" or "Paused";
    [JsonIgnore]
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string Speed
    {
        get => _speed;
        set { if (_speed != value) { _speed = value; OnPropertyChanged(); } }
    }

    public string Eta
    {
        get => _eta;
        set { if (_eta != value) { _eta = value; OnPropertyChanged(); } }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set { if (_errorMessage != value) { _errorMessage = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasError)); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
