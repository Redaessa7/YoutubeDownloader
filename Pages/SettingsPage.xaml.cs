using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using OcTubeDownloader.Services;

namespace OcTubeDownloader.Pages;

public partial class SettingsPage : Page
{
    public event Action? SettingsSaved;

    public SettingsPage()
    {
        InitializeComponent();
        LoadFromSettings();
    }

    public void LoadFromSettings()
    {
        var s = AppDataService.Settings;
        TxtDefaultFolder.Text = string.IsNullOrWhiteSpace(s.DefaultDownloadFolder)
            ? "Not set"
            : s.DefaultDownloadFolder;

        SelectComboByContent(ComboContainer, s.DefaultContainer);
        SelectComboByContent(ComboAudioFormat, s.DefaultAudioFormat);
        SelectComboByTag(ComboFragments, s.ConcurrentFragments.ToString());
        SelectComboByTag(ComboParallelDownloads, s.MaxConcurrentDownloads.ToString());
        SelectComboByTag(ComboSpeedLimit, s.SpeedLimit ?? string.Empty);

        ChkClipboard.IsChecked = s.AutoDetectClipboard;
        ChkTray.IsChecked = s.MinimizeToTray;
        ChkNotifications.IsChecked = s.ShowNotifications;
    }

    private void BtnBrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Select default download folder",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = AppDataService.Settings.DefaultDownloadFolder
        };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            TxtDefaultFolder.Text = dlg.SelectedPath;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var s = AppDataService.Settings;
        s.DefaultDownloadFolder = TxtDefaultFolder.Text == "Not set" ? "" : TxtDefaultFolder.Text;

        if (ComboContainer.SelectedItem is ComboBoxItem cItem)
            s.DefaultContainer = cItem.Content?.ToString() ?? "mp4";

        if (ComboAudioFormat.SelectedItem is ComboBoxItem aItem)
            s.DefaultAudioFormat = aItem.Content?.ToString() ?? "mp3";

        if (ComboFragments.SelectedItem is ComboBoxItem fItem &&
            int.TryParse(fItem.Tag?.ToString(), out int frag))
            s.ConcurrentFragments = frag;

        if (ComboParallelDownloads.SelectedItem is ComboBoxItem pItem &&
            int.TryParse(pItem.Tag?.ToString(), out int par))
            s.MaxConcurrentDownloads = par;

        if (ComboSpeedLimit.SelectedItem is ComboBoxItem sItem)
            s.SpeedLimit = sItem.Tag?.ToString() ?? "";

        s.AutoDetectClipboard = ChkClipboard.IsChecked == true;
        s.MinimizeToTray = ChkTray.IsChecked == true;
        s.ShowNotifications = ChkNotifications.IsChecked == true;

        AppDataService.SaveSettings();
        TxtSavedStatus.Text = "✓ Settings saved";
        SettingsSaved?.Invoke();
    }

    private void BtnReset_Click(object sender, RoutedEventArgs e)
    {
        AppDataService.ResetSettings();
        LoadFromSettings();
        TxtSavedStatus.Text = "Reset to defaults";
        SettingsSaved?.Invoke();
    }

    private static void SelectComboByContent(System.Windows.Controls.ComboBox combo, string value)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }
}
