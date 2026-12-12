using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using TextBox = System.Windows.Controls.TextBox;

namespace ChatGPTDesktop
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly MainWindow _main;
        private TextBox? _invalidField;
        private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValue = "ChatGPTDesktop";

        public SettingsWindow(MainWindow main, AppSettings settings)
        {
            InitializeComponent();
            // Compare edits with the values actually shown, even if the Windows
            // startup entry changed independently of the preferences file.
            _settings = settings.Copy();
            _settings.RunAtStartup = IsStartupRegistered(settings.RunAtStartup);
            _main = main;
            SourceInitialized += (_, _) => NativeWindowStyle.Apply(this);
            LoadIntoUi();
        }

        private void SettingsTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || e.OriginalSource != SettingsTabs ||
                SettingsTabs.SelectedContent is not FrameworkElement page) return;

            page.Opacity = 0;
            page.RenderTransform = new TranslateTransform(0, 8);
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
            page.RenderTransform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(190))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                });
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

            UserAgentCombo.SelectedIndex = _settings.UserAgent == UserAgentMode.Mobile ? 1 : 0;
            DefaultContextMenuCheck.IsChecked = _settings.DefaultContextMenuEnabled;
            ResizableWindowCheck.IsChecked = _settings.ResizableWindow;
            MinimizeToTrayCheck.IsChecked = _settings.MinimizeToTray;
            RunAtStartupCheck.IsChecked = _settings.RunAtStartup;

            HardwareAccelerationCheck.IsChecked = _settings.HardwareAccelerationEnabled;
            ReduceActivityWhenMinimizedCheck.IsChecked = _settings.ReduceActivityWhenMinimized;
            CacheCapText.Text = _settings.CacheSizeCapMB.ToString(CultureInfo.CurrentCulture);
            CleanupDaysText.Text = _settings.PeriodicCleanupDays.ToString(CultureInfo.CurrentCulture);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            string? folder = AppSettings.NormalizeDownloadFolder(DownloadFolderText.Text);
            if (folder == null)
            {
                ShowInputError(DownloadsTab, DownloadFolderText, "Enter a full folder path or choose Browse.");
                return;
            }
            if (DownloadDestination.HasFileInFolderPath(folder))
            {
                ShowInputError(DownloadsTab, DownloadFolderText, "Part of this path is a file. Choose a different folder.");
                return;
            }
            if (!int.TryParse(CacheCapText.Text, out int cap) || cap is < 64 or > 4096)
            {
                ShowInputError(StorageTab, CacheCapText, "Enter a cache limit from 64 to 4096 MB.");
                return;
            }
            if (!int.TryParse(CleanupDaysText.Text, out int days) || days is < 1 or > 180)
            {
                ShowInputError(StorageTab, CleanupDaysText, "Enter a cleanup interval from 1 to 180 days.");
                return;
            }

            // A failed write must not change the running app or a later automatic save.
            var edited = _settings.Copy();
            edited.EnablePasswordAutosave = PasswordAutosaveCheck.IsChecked == true;
            edited.EnableGeneralAutofill = GeneralAutofillCheck.IsChecked == true;
            edited.ClearBrowsingDataOnExit = ClearBrowsingDataOnExitCheck.IsChecked == true;
            edited.DefaultDownloadFolder = folder;
            edited.AskWhereToSaveDownloads = AskWhereToSaveCheck.IsChecked == true;
            edited.OpenFolderWhenDone = OpenFolderWhenDoneCheck.IsChecked == true;
            edited.UserAgent = UserAgentCombo.SelectedIndex == 1 ? UserAgentMode.Mobile : UserAgentMode.Desktop;
            edited.DefaultContextMenuEnabled = DefaultContextMenuCheck.IsChecked == true;
            edited.ResizableWindow = ResizableWindowCheck.IsChecked == true;
            edited.MinimizeToTray = MinimizeToTrayCheck.IsChecked == true;
            edited.RunAtStartup = RunAtStartupCheck.IsChecked == true;
            edited.HardwareAccelerationEnabled = HardwareAccelerationCheck.IsChecked == true;
            edited.ReduceActivityWhenMinimized = ReduceActivityWhenMinimizedCheck.IsChecked == true;
            edited.CacheSizeCapMB = cap;
            edited.PeriodicCleanupDays = days;

            var saved = AppSettings.Update(current => edited.ApplyEditsTo(current, _settings));
            if (saved == null)
            {
                ShowSaveHint("Settings could not be saved. Check access to your Local AppData folder.");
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

            bool presentationChanged = false;
            try { presentationChanged = _main.ApplySettings(saved); }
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
                    "Hardware acceleration changes after all ChatGPT Desktop windows close. Close any other windows first. Restart this window now?",
                    "Restart required",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (restart == MessageBoxResult.Yes)
                {
                    DialogResult = true;
                    _main.RestartApplication();
                    return;
                }
            }

            if (presentationChanged && System.Windows.MessageBox.Show(this,
                "Reload this page to apply the new presentation mode? Unsent text may be lost. You can also wait until the next page load.",
                "Presentation mode", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) == MessageBoxResult.Yes)
            {
                try { _main.WebView.Reload(); }
                catch
                {
                    System.Windows.MessageBox.Show(this, "Reopen the app to apply the new presentation mode.",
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
                return key?.GetValue(StartupValue) is string command && !string.IsNullOrWhiteSpace(command);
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

        private void ShowInputError(TabItem page, TextBox field, string message)
        {
            page.IsSelected = true;
            ShowSaveHint(message, field);
            field.Focus();
            field.SelectAll();
            field.BringIntoView();
        }

        private void ShowSaveHint(string message, TextBox? invalidField = null)
        {
            // An edit must not dismiss a newer message such as a pending cache clear.
            if (_invalidField != null)
            {
                _invalidField.TextChanged -= InvalidField_Edited;
                _invalidField.ClearValue(AutomationProperties.HelpTextProperty);
            }
            _invalidField = invalidField;
            if (invalidField != null)
            {
                AutomationProperties.SetHelpText(invalidField, message);
                invalidField.TextChanged += InvalidField_Edited;
            }
            SaveHint.Text = message;
        }

        private void InvalidField_Edited(object sender, TextChangedEventArgs e) =>
            ShowSaveHint("Save changes to apply your edits.");

        private void BrowseDownloadFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                using var dlg = new System.Windows.Forms.FolderBrowserDialog();
                dlg.SelectedPath = DownloadFolderText.Text;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    DownloadFolderText.Text = dlg.SelectedPath;
                }
            }
            catch { }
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
            SaveButton.IsEnabled = ClearCacheButton.IsEnabled = ClearAllDataButton.IsEnabled = false;
            try
            {
                ShowSaveHint(allData ? "Clearing all browsing data…" : "Clearing temporary browser data…");
                await _main.ClearBrowsingDataAsync(allData
                    ? CoreWebView2BrowsingDataKinds.AllProfile
                    : CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
                ShowSaveHint(allData ? "All browsing data cleared." : "Cache cleared.");
            }
            catch
            {
                ShowSaveHint(allData ? "Could not finish clearing browsing data." : "Could not clear the cache.");
            }
            finally
            {
                SaveButton.IsEnabled = ClearCacheButton.IsEnabled = ClearAllDataButton.IsEnabled = true;
            }
        }
    }
}
