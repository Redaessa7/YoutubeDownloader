using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace OcTubeDownloader.Models;

public class PlaylistVideoItem : INotifyPropertyChanged
{
    private bool _isSelected = true;

    public int Index { get; set; }
    public string Title { get; set; } = string.Empty;
    public string DurationText { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
