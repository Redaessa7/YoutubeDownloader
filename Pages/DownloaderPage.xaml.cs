using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OcTubeDownloader.Models;
using OcTubeDownloader.Services;
using OcTubeDownloader.Sources;

namespace OcTubeDownloader.Pages;

public partial class DownloaderPage : Page
{
    public event Action? NavigateToQueueRequested;

    private List<VideoFormat> _formatsList = new();
    private readonly ObservableCollection<PlaylistVideoItem> _playlistItems = new();
    private IMediaSource _currentSource = new YouTubeSource();
    private bool _isPlaylist;
    private string _playlistFolder = "";
    private long _bestAudioSize;
    private long _worstAudioSize;
    private string _videoDurationText = "";
    private CancellationTokenSource? _analyzeCts;

    public class VideoFormat
    {
        public string Id { get; set; } = "";
        public string Ext { get; set; } = "";
        public long VideoSize { get; set; }
        public bool IsEstimatedSize { get; set; }
        public int Height { get; set; }
        public bool HasAudio { get; set; }
        public string Note { get; set; } = "";
        public string Display { get; set; } = "";
    }

    public DownloaderPage()
    {
        InitializeComponent();
        ListPlaylistItems.ItemsSource = _playlistItems;
        ApplySettingsDefaults();
    }

    public void ApplySettingsDefaults()
    {
        var s = AppDataService.Settings;
        TxtParallelBadge.Text = $"⚡ {s.ConcurrentFragments}× PARALLEL";

        if (!string.IsNullOrWhiteSpace(s.DefaultDownloadFolder) && Directory.Exists(s.DefaultDownloadFolder))
        {
            _playlistFolder = s.DefaultDownloadFolder;
            TxtPlaylistFolder.Text = _playlistFolder;
            TxtPlaylistFolder.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
        }

        PopulateOutputFormatCombo();
    }

    public void LoadUrl(string url, bool autoAnalyze = false)
    {
        TxtUrl.Text = url;
        if (autoAnalyze)
            BtnAnalyze_Click(this, new RoutedEventArgs());
    }

    private void PopulateOutputFormatCombo()
    {
        if (ComboOutputFormat == null) return;
        bool audioOnly = RadioModeAudio?.IsChecked == true;
        string target = audioOnly
            ? AppDataService.Settings.DefaultAudioFormat
            : AppDataService.Settings.DefaultContainer;

        ComboOutputFormat.Items.Clear();
        string[] options = audioOnly ? ["mp3", "m4a", "opus"] : ["mp4", "mkv", "webm"];
        foreach (string opt in options)
            ComboOutputFormat.Items.Add(new ComboBoxItem { Content = opt });

        foreach (ComboBoxItem item in ComboOutputFormat.Items)
        {
            if (string.Equals(item.Content?.ToString(), target, StringComparison.OrdinalIgnoreCase))
            {
                ComboOutputFormat.SelectedItem = item;
                break;
            }
        }
        if (ComboOutputFormat.SelectedIndex < 0 && ComboOutputFormat.Items.Count > 0)
            ComboOutputFormat.SelectedIndex = 0;
    }

    private string GetSelectedOutputFormat()
        => (ComboOutputFormat.SelectedItem as ComboBoxItem)?.Content?.ToString()
           ?? (RadioModeAudio.IsChecked == true
               ? AppDataService.Settings.DefaultAudioFormat
               : AppDataService.Settings.DefaultContainer);

    private void ModeRadio_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        PopulateOutputFormatCombo();
        UpdateFormatModeUI();
    }

    private void AudioQuality_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshFormatDisplaySizes();
        UpdateFormatModeUI();
    }

    private void ComboOutputFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateFormatModeUI();
    }

    private void UpdateFormatModeUI()
    {
        bool audioOnly = RadioModeAudio.IsChecked == true;
        ComboFormats.IsEnabled = !audioOnly;
        ComboFormats.Opacity = audioOnly ? 0.45 : 1.0;

        if (audioOnly)
        {
            TxtQualityHeader.Text = "AUDIO EXTRACTION";
            string qText = RadioAudioHigh.IsChecked == true ? "Best" : "Smallest";
            string fmt = GetSelectedOutputFormat().ToUpperInvariant();
            long estAudio = RadioAudioHigh.IsChecked == true ? _bestAudioSize : _worstAudioSize;
            TxtFormatInfo.Text = $"Audio Only ({fmt} · {qText}) — Est. {YtDlpService.FormatBytes(estAudio)}";
        }
        else
        {
            TxtQualityHeader.Text = "SELECT VIDEO QUALITY";
            if (ComboFormats.SelectedItem is VideoFormat fmt)
            {
                long audioSz = fmt.HasAudio ? 0 : (RadioAudioHigh.IsChecked == true ? _bestAudioSize : _worstAudioSize);
                long total = fmt.VideoSize > 0 ? fmt.VideoSize + audioSz : 0;
                string sizeStr = total > 0 && fmt.IsEstimatedSize ? $"~{YtDlpService.FormatBytes(total)}" : YtDlpService.FormatBytes(total);
                TxtFormatInfo.Text = $"Format ID: {fmt.Id} · Output: {GetSelectedOutputFormat().ToUpperInvariant()} · Est. Total: {sizeStr}";
            }
            else
            {
                TxtFormatInfo.Text = "Select your preferred resolution above";
            }
        }
    }

    // ── URL Input Controls ───────────────────────────────────────────────────
    private void TxtUrl_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && BtnAnalyze.IsEnabled)
            BtnAnalyze_Click(this, new RoutedEventArgs());
    }

    private void TxtUrl_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool empty = string.IsNullOrEmpty(TxtUrl.Text);
        TxtPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        BtnClearUrl.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BtnPaste_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (System.Windows.Clipboard.ContainsText())
                TxtUrl.Text = System.Windows.Clipboard.GetText().Trim();
        }
        catch { }
    }

    private void BtnClearUrl_Click(object sender, RoutedEventArgs e)
    {
        TxtUrl.Clear();
        VideoCard.Visibility = Visibility.Collapsed;
        PlaylistCard.Visibility = Visibility.Collapsed;
        BtnDownload.IsEnabled = false;
        BtnAddToQueue.IsEnabled = false;
        SetStatus("Ready", "#666666");
    }

    // ── Analyze ──────────────────────────────────────────────────────────────
    private async void BtnAnalyze_Click(object sender, RoutedEventArgs e)
    {
        string url = TxtUrl.Text.Trim();
        if (string.IsNullOrEmpty(url)) return;

        BtnAnalyze.IsEnabled = false;
        BtnCancelAnalyze.Visibility = Visibility.Visible;
        BtnDownload.IsEnabled = false;
        BtnAddToQueue.IsEnabled = false;
        VideoCard.Visibility = Visibility.Collapsed;
        PlaylistCard.Visibility = Visibility.Collapsed;

        _currentSource = MediaSourceRegistry.Resolve(url);
        _isPlaylist = _currentSource.SupportsPlaylists && _currentSource.IsPlaylistUrl(url);

        SetStatus($"Analyzing ({_currentSource.Name})…", "#FF9900");

        if (_isPlaylist)
            await AnalyzePlaylist(url);
        else
            await AnalyzeVideo(url);

        BtnAnalyze.IsEnabled = true;
        BtnCancelAnalyze.Visibility = Visibility.Collapsed;
    }

    private void BtnCancelAnalyze_Click(object sender, RoutedEventArgs e)
    {
        _analyzeCts?.Cancel();
        SetStatus("Cancelling analysis…", "#FF9900");
    }

    private async Task AnalyzeVideo(string url)
    {
        var token = PrepareAnalyzeToken();

        try
        {
            string jsArgs = _currentSource.RequiresJsRuntime && !string.IsNullOrWhiteSpace(YtDlpService.JsRuntimeArgs)
                ? $"{YtDlpService.JsRuntimeArgs} "
                : "";
            string extraArgs = _currentSource.GetExtraAnalyzeArgs(url);
            if (!string.IsNullOrWhiteSpace(extraArgs)) extraArgs += " ";

            var startInfo = new ProcessStartInfo
            {
                FileName = YtDlpService.YtDlpPath,
                Arguments = $"--no-warnings --no-check-certificates --no-playlist {jsArgs}{extraArgs}--dump-json \"{url}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };

            var (json, analyzeError, analyzeExit) =
                await Task.Run(() =>
                {
                    using var proc = Process.Start(startInfo);
                    if (proc == null) return ("", "Could not start yt-dlp.exe.", -1);

                    var errLines = new List<string>();
                    using (token.Register(() => { try { proc.Kill(true); } catch { } }))
                    {
                        proc.ErrorDataReceived += (_, ev) =>
                        {
                            if (!string.IsNullOrEmpty(ev.Data))
                                lock (errLines) errLines.Add(ev.Data);
                        };
                        proc.BeginErrorReadLine();
                        string outJson = proc.StandardOutput.ReadToEnd();
                        proc.WaitForExit();
                        string err;
                        lock (errLines) err = string.Join('\n', errLines);
                        return (outJson, err, proc.ExitCode);
                    }
                }, token);

            if (token.IsCancellationRequested)
            {
                SetStatus("Analysis cancelled.", "#666666");
                return;
            }
            if (string.IsNullOrWhiteSpace(json) || analyzeExit != 0)
            {
                ShowAnalyzeError("Could not read video info.", analyzeError, analyzeExit);
                return;
            }

            var node = JsonNode.Parse(json);
            var formats = node?["formats"]?.AsArray();
            if (formats == null)
            {
                SetStatus("Format error", "#FF4444");
                return;
            }

            string title = node?["title"]?.ToString() ?? "Unknown Title";
            string channel = node?["uploader"]?.ToString() ?? "Unknown Channel";
            string thumbUrl = node?["thumbnail"]?.ToString() ?? "";
            double? duration = node?["duration"]?.GetValue<double>();
            _videoDurationText = YtDlpService.FormatDuration(duration);

            if (!string.IsNullOrEmpty(_videoDurationText))
            {
                TxtDuration.Text = _videoDurationText;
                DurationBadge.Visibility = Visibility.Visible;
            }
            else
            {
                DurationBadge.Visibility = Visibility.Collapsed;
            }

            var audioSizes = formats
                .Where(f => f?["vcodec"]?.ToString() == "none" && f?["acodec"]?.ToString() != "none")
                .Select(f =>
                {
                    long sz = (f!["filesize"] ?? f["filesize_approx"])?.GetValue<long>() ?? 0;
                    if (sz == 0 && duration is > 0)
                    {
                        double abr = 0;
                        try { abr = f["abr"]?.GetValue<double>() ?? f["tbr"]?.GetValue<double>() ?? 0; } catch { }
                        if (abr > 0) sz = (long)(abr * 1000.0 / 8.0 * duration.Value);
                    }
                    return sz;
                })
                .Where(sz => sz > 0)
                .ToList();

            _bestAudioSize = audioSizes.Count > 0 ? audioSizes.Max() : 0;
            _worstAudioSize = audioSizes.Count > 0 ? audioSizes.Min() : 0;

            _formatsList = formats
                .Where(f => f?["vcodec"]?.ToString() is string vc && vc != "none")
                .Select(f =>
                {
                    long size = (f!["filesize"] ?? f["filesize_approx"])?.GetValue<long>() ?? 0;
                    bool isEstimated = false;
                    double tbr = 0;
                    try { tbr = f["tbr"]?.GetValue<double>() ?? f["vbr"]?.GetValue<double>() ?? 0; } catch { }
                    if (size == 0 && tbr > 0 && duration is > 0)
                    {
                        size = (long)(tbr * 1000.0 / 8.0 * duration.Value);
                        isEstimated = true;
                    }

                    string ext = f["ext"]?.ToString() ?? "?";
                    string rawNote = f["format_note"]?.ToString() ?? "";
                    string resolution = f["resolution"]?.ToString() ?? "";
                    string acodec = f["acodec"]?.ToString() ?? "none";
                    int height = 0;
                    int width = 0;
                    try { height = f["height"]?.GetValue<int>() ?? 0; } catch { }
                    try { width = f["width"]?.GetValue<int>() ?? 0; } catch { }

                    string note;
                    if (!string.IsNullOrWhiteSpace(rawNote) &&
                        !rawNote.Equals("DASH video", StringComparison.OrdinalIgnoreCase))
                    {
                        note = rawNote;
                    }
                    else if (width > 0 && height > 0)
                    {
                        int shortSide = Math.Min(width, height);
                        note = tbr > 0
                            ? $"{shortSide}p ({width}×{height} · {tbr:F0}k)"
                            : $"{shortSide}p ({width}×{height})";
                    }
                    else if (!string.IsNullOrWhiteSpace(resolution))
                    {
                        note = tbr > 0 ? $"{resolution} ({tbr:F0}k)" : resolution;
                    }
                    else
                    {
                        note = f["format_id"]?.ToString() ?? "video";
                    }

                    return new VideoFormat
                    {
                        Id = f["format_id"]!.ToString(),
                        Ext = ext,
                        VideoSize = size,
                        IsEstimatedSize = isEstimated,
                        Height = height > 0 ? Math.Min(width > 0 ? width : height, height) : 0,
                        HasAudio = acodec != "none",
                        Note = note
                    };
                })
                .OrderByDescending(x => x.Height)
                .ThenByDescending(x => x.VideoSize)
                .ToList();

            RefreshFormatDisplaySizes();

            TxtTitle.Text = title;
            TxtChannel.Text = channel;
            ApplySourceBadge();
            ComboFormats.ItemsSource = _formatsList;
            if (_formatsList.Count > 0) ComboFormats.SelectedIndex = 0;

            VideoCard.Visibility = Visibility.Visible;
            BtnDownload.IsEnabled = true;
            BtnAddToQueue.IsEnabled = true;
            UpdateFormatModeUI();
            SetStatus("Ready to download", "#00D26A");

            _ = LoadThumbnailAsync(thumbUrl, token);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Analysis stopped.", "#666666");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Error: {ex.Message}");
            SetStatus("Analysis failed.", "#FF4444");
        }
    }

    private void ApplySourceBadge()
    {
        TxtSourceName.Text = _currentSource.Name;
        try
        {
            TxtSourceName.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_currentSource.BadgeColor));
            SourceBadge.Background   = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_currentSource.BadgeBackground));
        }
        catch { }
    }

    private void RefreshFormatDisplaySizes()
    {
        long audioSz = RadioAudioHigh.IsChecked == true ? _bestAudioSize : _worstAudioSize;
        foreach (var f in _formatsList)
        {
            long total = f.VideoSize > 0 ? (f.HasAudio ? f.VideoSize : f.VideoSize + audioSz) : 0;
            string sizeStr = total > 0 && f.IsEstimatedSize
                ? $"~{YtDlpService.FormatBytes(total)}"
                : YtDlpService.FormatBytes(total);
            f.Display = $"{f.Note} ({f.Ext}) — {sizeStr}";
        }
        if (ComboFormats.ItemsSource != null)
        {
            int idx = ComboFormats.SelectedIndex;
            ComboFormats.ItemsSource = null;
            ComboFormats.ItemsSource = _formatsList;
            if (idx >= 0 && idx < _formatsList.Count)
                ComboFormats.SelectedIndex = idx;
        }
    }

    private async Task LoadThumbnailAsync(string url, CancellationToken token)
    {
        if (string.IsNullOrEmpty(url)) return;
        try
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested) return;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(url, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                ImgThumbnail.Source = bmp;
            });
        }
        catch { }
    }

    private async Task AnalyzePlaylist(string url)
    {
        var token = PrepareAnalyzeToken();

        try
        {
            string jsArgs = _currentSource.RequiresJsRuntime && !string.IsNullOrWhiteSpace(YtDlpService.JsRuntimeArgs)
                ? $"{YtDlpService.JsRuntimeArgs} "
                : "";
            string extraArgs = _currentSource.GetExtraAnalyzeArgs(url);
            if (!string.IsNullOrWhiteSpace(extraArgs)) extraArgs += " ";

            var startInfo = new ProcessStartInfo
            {
                FileName = YtDlpService.YtDlpPath,
                Arguments = $"--flat-playlist --no-warnings --no-check-certificates {jsArgs}{extraArgs}--dump-json \"{url}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };

            var lines = new List<string>();
            var stdErr = new List<string>();
            int foundCount = 0;
            int playlistExit = -1;

            SetStatus("Searching for videos…", "#FF9900");
            PlaylistCard.Visibility = Visibility.Collapsed;
            TxtPlaylistFrom.Text = "";
            TxtPlaylistTo.Text = "";
            _playlistItems.Clear();

            await Task.Run(() =>
            {
                using var proc = Process.Start(startInfo);
                if (proc == null) return;

                using (token.Register(() => { try { proc.Kill(true); } catch { } }))
                {
                    proc.ErrorDataReceived += (_, ev) =>
                    {
                        if (!string.IsNullOrEmpty(ev.Data))
                            lock (stdErr) stdErr.Add(ev.Data);
                    };
                    proc.BeginErrorReadLine();

                    string? line;
                    while ((line = proc.StandardOutput.ReadLine()) != null)
                    {
                        if (token.IsCancellationRequested) break;
                        if (string.IsNullOrWhiteSpace(line)) continue;

                        lines.Add(line);
                        foundCount++;
                        if (foundCount % 5 == 0)
                            Dispatcher.Invoke(() => SetStatus($"Found {foundCount} videos…", "#FF9900"));
                    }
                    proc.WaitForExit();
                    playlistExit = proc.ExitCode;
                }
            }, token);

            if (token.IsCancellationRequested)
            {
                SetStatus("Analysis cancelled.", "#666666");
                return;
            }

            if (lines.Count == 0)
            {
                string err;
                lock (stdErr) err = string.Join('\n', stdErr.TakeLast(8));
                ShowAnalyzeError("No videos found in playlist.", err, playlistExit);
                return;
            }

            string playlistTitle = "Unknown Playlist";
            string playlistChannel = "Unknown Channel";

            for (int i = 0; i < lines.Count; i++)
            {
                try
                {
                    var itemNode = JsonNode.Parse(lines[i]);
                    if (i == 0)
                    {
                        playlistTitle = itemNode?["playlist_title"]?.ToString()
                            ?? itemNode?["playlist"]?.ToString()
                            ?? "YouTube Playlist";
                        playlistChannel = itemNode?["uploader"]?.ToString()
                            ?? itemNode?["channel"]?.ToString()
                            ?? "Unknown Channel";
                    }

                    double? dur = null;
                    try { dur = itemNode?["duration"]?.GetValue<double>(); } catch { }

                    string rawUrl = itemNode?["url"]?.ToString()
                        ?? itemNode?["webpage_url"]?.ToString()
                        ?? itemNode?["id"]?.ToString()
                        ?? "";
                    string normalizedUrl = NormalizePlaylistEntryUrl(rawUrl, _currentSource);

                    _playlistItems.Add(new PlaylistVideoItem
                    {
                        Index = i + 1,
                        Title = itemNode?["title"]?.ToString() ?? $"Video {i + 1}",
                        DurationText = YtDlpService.FormatDuration(dur),
                        Url = normalizedUrl,
                        IsSelected = true
                    });
                }
                catch { }
            }

            TxtPlaylistTitle.Text = playlistTitle;
            TxtPlaylistChannel.Text = playlistChannel;
            TxtVideoCount.Text = _playlistItems.Count.ToString();

            PlaylistCard.Visibility = Visibility.Visible;
            BtnDownload.IsEnabled = true;
            BtnAddToQueue.IsEnabled = true;
            SetStatus($"Playlist ready — {_playlistItems.Count} videos", "#00D26A");
        }
        catch (OperationCanceledException)
        {
            SetStatus("Analysis stopped.", "#666666");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Error: {ex.Message}");
            SetStatus("Analysis failed.", "#FF4444");
        }
    }

    private void BtnSelectAllPlaylist_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _playlistItems) item.IsSelected = true;
    }

    private void BtnDeselectAllPlaylist_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _playlistItems) item.IsSelected = false;
    }

    private void BtnChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Choose base folder for playlist (a subfolder will be created)",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = _playlistFolder
        };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            _playlistFolder = dlg.SelectedPath;
            TxtPlaylistFolder.Text = _playlistFolder;
            TxtPlaylistFolder.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
        }
    }

    private void ComboFormats_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => UpdateFormatModeUI();

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static string NormalizePlaylistEntryUrl(string rawUrl, IMediaSource source)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return string.Empty;
        rawUrl = rawUrl.Trim();
        if (rawUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            rawUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return rawUrl;

        if (source is YouTubeSource && !rawUrl.Contains('/'))
            return $"https://www.youtube.com/watch?v={rawUrl}";

        return rawUrl;
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Download";
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.');
        if (name.Length > 120)
            name = name[..120].Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(name))
            return "Download";
        if (ReservedWindowsNames.Contains(name))
            name = "_" + name;
        return name;
    }

    // ── Build QueueItem from current UI ──────────────────────────────────────
    private QueueItem? BuildQueueItem(bool promptForPath)
    {
        bool audioOnly = RadioModeAudio.IsChecked == true;
        string container = GetSelectedOutputFormat();
        bool highAudio = RadioAudioHigh.IsChecked == true;

        if (_isPlaylist)
        {
            if (string.IsNullOrEmpty(_playlistFolder) || !Directory.Exists(_playlistFolder))
            {
                if (!promptForPath)
                {
                    System.Windows.MessageBox.Show("Please choose a valid save folder first.",
                        "No Folder Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return null;
                }
                BtnChooseFolder_Click(this, new RoutedEventArgs());
                if (string.IsNullOrEmpty(_playlistFolder) || !Directory.Exists(_playlistFolder))
                    return null;
            }

            string from = TxtPlaylistFrom.Text.Trim();
            string to = TxtPlaylistTo.Text.Trim();
            string playlistItemsArg = "";
            List<PlaylistVideoItem> selectedEntries;

            if (!string.IsNullOrEmpty(from) || !string.IsNullOrEmpty(to))
            {
                int startIdx = int.TryParse(from, out int sVal) ? Math.Max(1, sVal) : 1;
                int endIdx = int.TryParse(to, out int eVal) ? Math.Min(_playlistItems.Count, eVal) : _playlistItems.Count;
                if (endIdx < startIdx) endIdx = startIdx;
                playlistItemsArg = $"{startIdx}:{endIdx}";
                selectedEntries = _playlistItems.Where(x => x.Index >= startIdx && x.Index <= endIdx).ToList();
            }
            else
            {
                selectedEntries = _playlistItems.Where(x => x.IsSelected).ToList();
                if (selectedEntries.Count == 0)
                {
                    System.Windows.MessageBox.Show("Please select at least one video from the playlist.",
                        "No Videos Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return null;
                }
                if (selectedEntries.Count < _playlistItems.Count)
                    playlistItemsArg = string.Join(",", selectedEntries.Select(x => x.Index));
            }

            // Create dedicated subfolder named after the playlist
            string playlistSubfolder = Path.Combine(_playlistFolder, SanitizeFileName(TxtPlaylistTitle.Text));
            try { Directory.CreateDirectory(playlistSubfolder); } catch { }

            string qFilter = BuildPlaylistQualityFilter();
            string qLabel = (ComboPlaylistQuality.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Best";

            var qItem = new QueueItem
            {
                Url = TxtUrl.Text.Trim(),
                Title = TxtPlaylistTitle.Text,
                Channel = TxtPlaylistChannel.Text,
                IsPlaylist = true,
                IsAudioOnly = audioOnly,
                FormatId = qFilter,
                FormatDisplay = audioOnly
                    ? $"Playlist ({selectedEntries.Count}) · {container.ToUpperInvariant()}"
                    : $"Playlist ({selectedEntries.Count}) · {qLabel} {container.ToUpperInvariant()}",
                Container = container,
                AudioHighQuality = highAudio,
                OutputPath = playlistSubfolder,
                PlaylistItemsArg = playlistItemsArg,
                TotalVideos = selectedEntries.Count
            };

            foreach (var v in selectedEntries)
            {
                qItem.PlaylistEntries.Add(new QueuePlaylistEntry
                {
                    Index = v.Index,
                    Title = v.Title,
                    Url = NormalizePlaylistEntryUrl(v.Url, _currentSource),
                    Status = "Pending"
                });
            }

            return qItem;
        }
        else
        {
            VideoFormat? selected = ComboFormats.SelectedItem as VideoFormat;
            if (!audioOnly && selected == null)
            {
                System.Windows.MessageBox.Show("Please select a quality first.", "No Format Selected",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            string cleanTitle = SanitizeFileName(TxtTitle.Text);
            string ext = container;
            string outputPath;

            if (promptForPath)
            {
                string initialDir = !string.IsNullOrWhiteSpace(AppDataService.Settings.DefaultDownloadFolder)
                    && Directory.Exists(AppDataService.Settings.DefaultDownloadFolder)
                    ? AppDataService.Settings.DefaultDownloadFolder
                    : "";

                var sfd = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = $"{ext.ToUpperInvariant()} File|*.{ext}",
                    FileName = $"{cleanTitle}.{ext}",
                    InitialDirectory = initialDir,
                    RestoreDirectory = true
                };
                if (sfd.ShowDialog() != true) return null;
                outputPath = sfd.FileName;
            }
            else
            {
                string dir = !string.IsNullOrWhiteSpace(AppDataService.Settings.DefaultDownloadFolder)
                    && Directory.Exists(AppDataService.Settings.DefaultDownloadFolder)
                    ? AppDataService.Settings.DefaultDownloadFolder
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                outputPath = Path.Combine(dir, $"{cleanTitle}.{ext}");
            }

            return new QueueItem
            {
                Url = TxtUrl.Text.Trim(),
                Title = TxtTitle.Text,
                Channel = TxtChannel.Text,
                IsPlaylist = false,
                IsAudioOnly = audioOnly,
                FormatId = selected?.Id ?? "bestvideo",
                FormatDisplay = audioOnly
                    ? $"{ext.ToUpperInvariant()} Audio"
                    : $"{selected?.Note} {ext.ToUpperInvariant()}",
                Container = container,
                AudioHighQuality = highAudio,
                OutputPath = outputPath,
                TotalVideos = 1
            };
        }
    }

    private void BtnAddToQueue_Click(object sender, RoutedEventArgs e)
    {
        var item = BuildQueueItem(promptForPath: false);
        if (item == null) return;

        DownloadQueueService.Enqueue(item, autoStart: true);
        SetStatus($"Added to Queue: {item.Title}", "#00D26A");
    }

    private void BtnDownload_Click(object sender, RoutedEventArgs e)
    {
        var item = BuildQueueItem(promptForPath: true);
        if (item == null) return;

        DownloadQueueService.Enqueue(item, autoStart: true);
        SetStatus($"Queued: {item.Title}", "#00D26A");
        NavigateToQueueRequested?.Invoke();
    }

    private string BuildPlaylistQualityFilter()
    {
        if (ComboPlaylistQuality.SelectedItem is not ComboBoxItem item)
            return "bestvideo";

        return item.Content?.ToString() switch
        {
            "1080p" => "bestvideo[height<=1080]",
            "720p" => "bestvideo[height<=720]",
            "480p" => "bestvideo[height<=480]",
            "360p" => "bestvideo[height<=360]",
            "Worst Quality (smallest)" => "worstvideo",
            _ => "bestvideo"
        };
    }

    private void SetStatus(string text, string hexColor)
    {
        TxtStatus.Text = text;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hexColor);
            StatusDot.Fill = new SolidColorBrush(color);
        }
        catch { }
    }

    private void ShowAnalyzeError(string summary, string stdErr, int exitCode)
    {
        string details = string.IsNullOrWhiteSpace(stdErr) ? "" : "\n\n" + stdErr.Trim();
        string hint = YtDlpService.FriendlyHint(stdErr);
        System.Windows.MessageBox.Show($"{summary} (exit {exitCode})."
            + details + hint, "Analysis failed",
            MessageBoxButton.OK, MessageBoxImage.Error);
        SetStatus("Analysis failed.", "#FF4444");
    }

    private CancellationToken PrepareAnalyzeToken()
    {
        _analyzeCts?.Cancel();
        _analyzeCts?.Dispose();
        _analyzeCts = new CancellationTokenSource();
        return _analyzeCts.Token;
    }
}
