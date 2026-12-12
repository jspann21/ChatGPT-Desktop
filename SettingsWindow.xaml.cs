using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using CheckBox = System.Windows.Controls.CheckBox;
using TextBox = System.Windows.Controls.TextBox;

namespace ChatGPTDesktop
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly MainWindow _main;
        private double _zoom;
        private bool _clearingData;
        private TextBox? _invalidField;
        private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValue = "ChatGPTDesktop";

        public string VersionLabel { get; } = $"Version {typeof(App).Assembly.GetName().Version?.ToString(3)}";

        public SettingsWindow(MainWindow main, AppSettings settings)
        {
            InitializeComponent();
            _main = main;
            // Snapshot what this window actually shows. Other windows can have a
            // different zoom, and the Windows startup entry can change independently.
            _settings = settings with
            {
                ZoomFactor = main.PageZoom,
                RunAtStartup = IsStartupRegistered(settings.RunAtStartup)
            };
            SourceInitialized += (_, _) => NativeWindowStyle.Apply(this);
            LoadIntoUi();
            SettingsTabs.AddHandler(CheckBox.CheckedEvent, new RoutedEventHandler(PreferenceChanged));
            SettingsTabs.AddHandler(CheckBox.UncheckedEvent, new RoutedEventHandler(PreferenceChanged));
            SettingsTabs.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler(PreferenceChanged));
            UserAgentCombo.SelectionChanged += PreferenceChanged;
            UpdateSaveState();
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

        private void LoadIntoUi()
        {
            PasswordAutosaveCheck.IsChecked = _settings.EnablePasswordAutosave;
            GeneralAutofillCheck.IsChecked = _settings.EnableGeneralAutofill;
            ClearBrowsingDataOnExitCheck.IsChecked = _settings.ClearBrowsingDataOnExit;
            DownloadFolderText.Text = _settings.DefaultDownloadFolder;
            AskWhereToSaveCheck.IsChecked = _settings.AskWhereToSaveDownloads;
            OpenFolderWhenDoneCheck.IsChecked = _settings.OpenFolderWhenDone;
            ResetFolderButton.ToolTip = AppSettings.UserDownloadsFolder;

            UserAgentCombo.SelectedIndex = _settings.UserAgent == UserAgentMode.Mobile ? 1 : 0;
            DefaultContextMenuCheck.IsChecked = _settings.DefaultContextMenuEnabled;
            ZoomMenuCheck.IsChecked = _settings.CustomZoomMenuEnabled;
            KeyboardZoomCheck.IsChecked = _settings.KeyboardZoomEnabled;
            PinchZoomCheck.IsChecked = _settings.PinchZoomEnabled;
            _zoom = _settings.ZoomFactor;
            ResizableWindowCheck.IsChecked = _settings.ResizableWindow;
            MinimizeToTrayCheck.IsChecked = _settings.MinimizeToTray;
            RunAtStartupCheck.IsChecked = _settings.RunAtStartup;

            HardwareAccelerationCheck.IsChecked = _settings.HardwareAccelerationEnabled;
            ReduceActivityWhenMinimizedCheck.IsChecked = _settings.ReduceActivityWhenMinimized;
            CacheCapText.Text = _settings.CacheSizeCapMB.ToString(CultureInfo.CurrentCulture);
            CleanupDaysText.Text = _settings.PeriodicCleanupDays.ToString(CultureInfo.CurrentCulture);
            CapHint.Text = $"Clear the disk cache if it exceeds this size ({AppSettings.MinCacheSizeMB}–{AppSettings.MaxCacheSizeMB} MB).";
            DaysHint.Text = $"Check the size every {AppSettings.MinCheckDays}–{AppSettings.MaxCheckDays} days, or on the next launch if overdue.";
            LastCheck.Text = _settings.LastCleanupUtc is DateTime last && last <= DateTime.UtcNow
                ? $"Last checked {last.ToLocalTime():g}"
                : "The first cache check is pending.";
        }

        private AppSettings ReadEdits()
        {
            return _settings with
            {
                EnablePasswordAutosave = PasswordAutosaveCheck.IsChecked == true,
                EnableGeneralAutofill = GeneralAutofillCheck.IsChecked == true,
                ClearBrowsingDataOnExit = ClearBrowsingDataOnExitCheck.IsChecked == true,
                DefaultDownloadFolder = DownloadFolderText.Text.Trim(),
                AskWhereToSaveDownloads = AskWhereToSaveCheck.IsChecked == true,
                OpenFolderWhenDone = OpenFolderWhenDoneCheck.IsChecked == true,
                UserAgent = UserAgentCombo.SelectedIndex == 1 ? UserAgentMode.Mobile : UserAgentMode.Desktop,
                DefaultContextMenuEnabled = DefaultContextMenuCheck.IsChecked == true,
                CustomZoomMenuEnabled = ZoomMenuCheck.IsChecked == true,
                KeyboardZoomEnabled = KeyboardZoomCheck.IsChecked == true,
                PinchZoomEnabled = PinchZoomCheck.IsChecked == true,
                ZoomFactor = _zoom,
                ResizableWindow = ResizableWindowCheck.IsChecked == true,
                MinimizeToTray = MinimizeToTrayCheck.IsChecked == true,
                RunAtStartup = RunAtStartupCheck.IsChecked == true,
                HardwareAccelerationEnabled = HardwareAccelerationCheck.IsChecked == true,
                ReduceActivityWhenMinimized = ReduceActivityWhenMinimizedCheck.IsChecked == true,
                CacheSizeCapMB = int.TryParse(CacheCapText.Text, out int cap) ? cap : 0,
                PeriodicCleanupDays = int.TryParse(CleanupDaysText.Text, out int days) ? days : 0
            };
        }

        private void PreferenceChanged(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is not (CheckBox or TextBox) && sender != UserAgentCombo) return;
            if (e.OriginalSource == _invalidField) ClearInputError();
            UpdateSaveState();
        }

        private void UpdateSaveState()
        {
            var edited = ReadEdits();
            ZoomValue.Content = $"{_zoom * 100:0.#}%";
            AutomationProperties.SetName(ZoomValue, $"Page zoom {ZoomValue.Content}. Reset to 100%.");
            ZoomInButton.IsEnabled = AppSettings.ClampZoom(_zoom + _settings.ZoomStep) > _zoom;
            ZoomOutButton.IsEnabled = AppSettings.ClampZoom(_zoom - _settings.ZoomStep) < _zoom;
            ResetFolderButton.IsEnabled = !string.Equals(edited.DefaultDownloadFolder, AppSettings.UserDownloadsFolder,
                StringComparison.OrdinalIgnoreCase);
            FolderHint.Text = edited.AskWhereToSaveDownloads
                ? "Save As starts here when the folder is available."
                : "Automatic downloads go here. The app can create a missing folder.";

            SaveButton.IsEnabled = !_clearingData && edited != _settings;
            if (_clearingData || _invalidField != null) return;
            string hint = edited == _settings ? "No unsaved changes" :
                edited.HardwareAccelerationEnabled != _settings.HardwareAccelerationEnabled ? "Restart all windows to apply hardware changes." :
                edited.UserAgent != _settings.UserAgent || edited.KeyboardZoomEnabled != _settings.KeyboardZoomEnabled ||
                edited.PinchZoomEnabled != _settings.PinchZoomEnabled ? "Some changes take effect on the next page load." :
                "Unsaved changes";
            ShowSaveHint(hint);
        }

        private void ChangeZoom(double value)
        {
            _zoom = AppSettings.ClampZoom(Math.Round(value, 10));
            UpdateSaveState();
        }

        private void ZoomOut_Click(object sender, RoutedEventArgs e) => ChangeZoom(_zoom - _settings.ZoomStep);
        private void ZoomIn_Click(object sender, RoutedEventArgs e) => ChangeZoom(_zoom + _settings.ZoomStep);
        private void ResetZoom_Click(object sender, RoutedEventArgs e) => ChangeZoom(1);
        private void ResetFolder_Click(object sender, RoutedEventArgs e) => DownloadFolderText.Text = AppSettings.UserDownloadsFolder;

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_clearingData) return;
            // A failed write must not change the running app or a later automatic save.
            var edited = ReadEdits();
            string? folder = AppSettings.NormalizeDownloadFolder(edited.DefaultDownloadFolder);
            if (folder == null)
            {
                ShowInputError(DownloadsTab, DownloadFolderText, "Enter a full folder path or choose Browse.");
                return;
            }
            if (edited.DefaultDownloadFolder != _settings.DefaultDownloadFolder && DownloadDestination.HasFileInFolderPath(folder))
            {
                ShowInputError(DownloadsTab, DownloadFolderText, "Part of this path is a file. Choose a different folder.");
                return;
            }
            edited.DefaultDownloadFolder = folder;
            if (edited.CacheSizeCapMB is < AppSettings.MinCacheSizeMB or > AppSettings.MaxCacheSizeMB)
            {
                ShowInputError(StorageTab, CacheCapText, $"Enter a whole number from {AppSettings.MinCacheSizeMB} to {AppSettings.MaxCacheSizeMB} MB.");
                return;
            }
            if (edited.PeriodicCleanupDays is < AppSettings.MinCheckDays or > AppSettings.MaxCheckDays)
            {
                ShowInputError(StorageTab, CleanupDaysText, $"Enter a whole number from {AppSettings.MinCheckDays} to {AppSettings.MaxCheckDays} days.");
                return;
            }

            var saved = AppSettings.Update(current => edited.ApplyEditsTo(current, _settings));
            if (saved == null)
            {
                ShowSaveHint("Could not save changes. Check access to your Local AppData folder.", error: true);
                return;
            }

            // A save in another copy of the app must not silently redirect the startup entry.
            if (edited.RunAtStartup != _settings.RunAtStartup && !TrySetStartupRegistration(edited.RunAtStartup))
            {
                saved.RunAtStartup = _settings.RunAtStartup;
                AppSettings.Update(current => current.RunAtStartup = _settings.RunAtStartup);
                System.Windows.MessageBox.Show(this,
                    "Windows could not change Launch at sign-in. Your other settings were saved.",
                    "Launch at sign-in", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            bool reloadNeeded = false;
            try { reloadNeeded = _main.ApplySettings(saved, edited.ZoomFactor != _settings.ZoomFactor); }
            catch
            {
                System.Windows.MessageBox.Show(this,
                    "Your settings were saved, but some could not be applied. Reopen the app to try again.",
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            if (edited.HardwareAccelerationEnabled != _settings.HardwareAccelerationEnabled &&
                _main.HardwareRestartRequired)
            {
                var restart = System.Windows.MessageBox.Show(
                    this,
                    "Close other ChatGPT Desktop windows first to apply the hardware change. Restart this window now? Unsent text may be lost.",
                    "Restart required",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information,
                    MessageBoxResult.No);

                if (restart == MessageBoxResult.Yes)
                {
                    DialogResult = true;
                    _main.RestartApplication();
                    return;
                }
            }

            if (reloadNeeded && System.Windows.MessageBox.Show(this,
                "Reload to apply the new page settings now? Unsent text may be lost. Choose No to wait for the next page load.",
                "Page and zoom", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) == MessageBoxResult.Yes)
            {
                try { _main.WebView.Reload(); }
                catch
                {
                    System.Windows.MessageBox.Show(this, "Reopen the app to apply the new page settings.",
                        "Reload unavailable", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }

            DialogResult = true;
        }

        private static bool IsStartupRegistered(bool fallback)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
                if (key?.GetValue(StartupValue) is not string command) return false;
                string path = command.Trim().Trim('"');
                return !string.IsNullOrWhiteSpace(Environment.ProcessPath) &&
                    string.Equals(path, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
            }
            catch { return fallback; }
        }

        private static bool TrySetStartupRegistration(bool enabled)
        {
            try
            {
                if (enabled)
                {
                    if (string.IsNullOrWhiteSpace(Environment.ProcessPath)) return false;
                    using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
                    key.SetValue(StartupValue, $"\"{Environment.ProcessPath}\"");
                }
                else
                {
                    using var key = Registry.CurrentUser.OpenSubKey(StartupKey, writable: true);
                    key?.DeleteValue(StartupValue, throwOnMissingValue: false);
                }
                return true;
            }
            catch { return false; }
        }

        private TextBlock ProblemFor(TextBox field) =>
            field == DownloadFolderText ? FolderProblem : field == CacheCapText ? CapProblem : DaysProblem;

        private void ShowInputError(TabItem page, TextBox field, string message)
        {
            ClearInputError();
            page.IsSelected = true;
            _invalidField = field;
            field.Tag = "Invalid";
            AutomationProperties.SetHelpText(field, message);
            ProblemFor(field).Text = message;
            ShowSaveHint("Check the highlighted setting.", error: true);
            field.Focus();
            field.SelectAll();
            field.BringIntoView();
        }

        private void ClearInputError()
        {
            if (_invalidField == null) return;
            ProblemFor(_invalidField).Text = string.Empty;
            _invalidField.ClearValue(TagProperty);
            _invalidField.ClearValue(AutomationProperties.HelpTextProperty);
            _invalidField = null;
        }

        private void ShowSaveHint(string message, bool error = false)
        {
            SaveHint.SetResourceReference(ForegroundProperty, error ? "DialogWarning" : "DialogMuted");
            SaveHint.Text = message;
        }

        private void BrowseDownloadFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string? folder = AppSettings.NormalizeDownloadFolder(DownloadFolderText.Text);
                var dialog = new OpenFolderDialog
                {
                    Title = "Choose a download folder",
                    InitialDirectory = Directory.Exists(folder) ? folder : AppSettings.UserDownloadsFolder
                };
                if (dialog.ShowDialog(this) == true)
                    DownloadFolderText.Text = dialog.FolderName;
            }
            catch
            {
                ShowInputError(DownloadsTab, DownloadFolderText, "Could not open the folder picker. Enter a full path here.");
            }
        }

        private async void ClearCacheNow_Click(object sender, RoutedEventArgs e) =>
            await ClearDataAsync(allData: false);

        private async void ClearAllDataNow_Click(object sender, RoutedEventArgs e)
        {
            if (System.Windows.MessageBox.Show(
                    this,
                    "This removes cookies, history, saved passwords, autofill, permissions, and site data from the shared app profile. " +
                    "Downloaded files will stay on disk. This page will reload and you may lose unsent text. " +
                    "Close other windows first if you have private chats open there. Continue?",
                    "Clear all browsing data",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }

            await ClearDataAsync(allData: true);
        }

        private async Task ClearDataAsync(bool allData)
        {
            if (_clearingData) return;
            _clearingData = true;
            SaveButton.IsEnabled = ClearCacheButton.IsEnabled = ClearAllDataButton.IsEnabled = false;
            try
            {
                ShowSaveHint(allData ? "Clearing all browsing data…" : "Clearing cached files…");
                await _main.ClearBrowsingDataAsync(allData
                    ? CoreWebView2BrowsingDataKinds.AllProfile
                    : CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
                ShowSaveHint(allData ? "Browsing data cleared." : "Cache cleared.");
            }
            catch
            {
                ShowSaveHint(allData ? "Could not finish clearing browsing data." : "Could not clear the cache.", error: true);
            }
            finally
            {
                _clearingData = false;
                ClearCacheButton.IsEnabled = ClearAllDataButton.IsEnabled = true;
                SaveButton.IsEnabled = ReadEdits() != _settings;
            }
        }
    }
}
