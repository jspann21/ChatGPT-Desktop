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
        private CancellationTokenSource? _cacheScan;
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
            DaysHint.Text = $"Choose {AppSettings.MinCheckDays}–{AppSettings.MaxCheckDays} days. Overdue checks run at launch.";
        }

        private async void CacheUsage_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (CacheUsage.IsVisible) await RefreshCacheUsageAsync();
            else _cacheScan?.Cancel();
        }

        private async Task RefreshCacheUsageAsync()
        {
            _cacheScan?.Cancel();
            if (_clearingData || !CacheUsage.IsVisible) return;
            using var scan = new CancellationTokenSource();
            _cacheScan = scan;
            CacheUsage.Text = "Measuring…";
            try
            {
                long bytes = await _main.MeasureDiskCacheAsync(long.MaxValue, scan.Token);
                if (scan.IsCancellationRequested) return;
                CacheUsage.Text = bytes switch
                {
                    0 => "0 MB",
                    < 1024 * 1024 => "< 1 MB",
                    _ => $"{bytes / (1024d * 1024d):N1} MB"
                };
            }
            catch (OperationCanceledException) when (scan.IsCancellationRequested) { }
            catch
            {
                if (!scan.IsCancellationRequested) CacheUsage.Text = "Unavailable";
            }
            finally
            {
                if (_cacheScan == scan)
                {
                    _cacheScan = null;
                    if (!scan.IsCancellationRequested)
                    {
                        var last = AppSettings.LoadOrDefault(_settings).LastCleanupUtc;
                        LastCheck.Text = last is DateTime time && time <= DateTime.UtcNow
                            ? $"Last automatic check {time.ToLocalTime():g}"
                            : "An automatic check is pending.";
                    }
                }
            }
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
            if (_invalidField != null) return;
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
            // A round trip through the +/- buttons can differ from the browser by a few ulps.
            if (Math.Abs(_zoom - _settings.ZoomFactor) < 1e-9) _zoom = _settings.ZoomFactor;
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
            string? folder = AppSettings.NormalizeDownloadFolder(edited.DefaultDownloadFolder, out string problem);
            if (folder == null)
            {
                ShowInputError(DownloadsTab, DownloadFolderText, problem);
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
                ActionDialog.Inform(this, "Launch at sign-in",
                    "Windows could not change Launch at sign-in. Your other settings were saved.");
            }

            bool reloadNeeded = false;
            try { reloadNeeded = _main.ApplySettings(saved, edited.ZoomFactor != _settings.ZoomFactor); }
            catch
            {
                ActionDialog.Inform(this, "Settings saved",
                    "Some changes could not be applied. Reopen the app to try again.");
            }

            if (edited.HardwareAccelerationEnabled != _settings.HardwareAccelerationEnabled &&
                _main.HardwareRestartRequired)
            {
                string message = "Close other ChatGPT Desktop windows first to apply the hardware change. " +
                    "Restarting now may discard unsent text.";
                if (reloadNeeded) message += " Page settings will apply on the next load.";
                if (ActionDialog.Ask(this, "Restart this window?", message, "Restart now", "Later"))
                {
                    DialogResult = true;
                    _main.RestartApplication();
                    return;
                }
            }
            else if (reloadNeeded && ActionDialog.Ask(this, "Reload this page?",
                "Your settings are saved. Reloading now may discard unsent text. You can also wait until the next page load.",
                "Reload now", "Later"))
            {
                try { _main.WebView.Reload(); }
                catch
                {
                    ActionDialog.Inform(this, "Reload unavailable", "Reopen the app to apply the new page settings.");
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
            if (!ActionDialog.Ask(this, "Clear all browsing data?",
                "This signs you out and removes cookies, site data, history, cache, saved passwords, autofill and permissions from the shared app profile. " +
                "Downloaded files and chats in your account stay. This page will reload and you may lose unsent text. " +
                "Close other windows first if you have private chats open there.", "Clear all data", destructive: true))
            {
                return;
            }

            await ClearDataAsync(allData: true);
        }

        private async Task ClearDataAsync(bool allData)
        {
            if (_clearingData) return;
            _clearingData = true;
            _cacheScan?.Cancel();
            CacheUsage.Text = "Clearing…";
            SaveButton.IsEnabled = ClearCacheButton.IsEnabled = ClearAllDataButton.IsEnabled = false;
            // Cleanup is immediate and independent of the unsaved settings in the footer.
            var result = allData ? PrivacyResult : CacheResult;
            result.SetResourceReference(ForegroundProperty, "DialogMuted");
            result.Text = allData ? "Clearing all browsing data…" : "Clearing cached files…";
            try
            {
                await _main.ClearBrowsingDataAsync(allData
                    ? CoreWebView2BrowsingDataKinds.AllProfile
                    : CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
                result.SetResourceReference(ForegroundProperty, "DialogAccent");
                result.Text = allData ? "Browsing data cleared." : "Cache cleared.";
            }
            catch
            {
                result.SetResourceReference(ForegroundProperty, "DialogWarning");
                result.Text = allData ? "Could not finish clearing browsing data." : "Could not clear the cache.";
            }
            finally
            {
                _clearingData = false;
                ClearCacheButton.IsEnabled = ClearAllDataButton.IsEnabled = true;
                SaveButton.IsEnabled = ReadEdits() != _settings;
                await RefreshCacheUsageAsync();
            }
        }
    }
}
