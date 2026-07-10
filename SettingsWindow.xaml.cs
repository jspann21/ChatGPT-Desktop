using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Button = System.Windows.Controls.Button;
using RadioButton = System.Windows.Controls.RadioButton;

namespace ChatGPTDesktop
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly MainWindow _main;
        private readonly bool _hardwareAccelerationEnabledAtOpen;

        public SettingsWindow(MainWindow main, AppSettings settings)
        {
            InitializeComponent();
            _settings = settings;
            _main = main;
            _hardwareAccelerationEnabledAtOpen = settings.HardwareAccelerationEnabled;
            SourceInitialized += (_, _) => NativeWindowStyle.Apply(this);
            LoadIntoUi();
        }

        private void Navigation_Checked(object sender, RoutedEventArgs e)
        {
            if (SettingsTabs is null || sender is not RadioButton item ||
                !int.TryParse(item.Uid, out int pageIndex))
            {
                return;
            }

            SettingsTabs.SelectedIndex = pageIndex;
            if (!IsLoaded || SettingsTabs.SelectedContent is not FrameworkElement page) return;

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

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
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

            // Theme selection removed; force dark
            _settings.Theme = AppTheme.Dark;
            UserAgentCombo.SelectedIndex = _settings.UserAgent == UserAgentMode.Mobile ? 1 : 0;
            DefaultContextMenuCheck.IsChecked = _settings.DefaultContextMenuEnabled;
            ResizableWindowCheck.IsChecked = _settings.ResizableWindow;
            MinimizeToTrayCheck.IsChecked = _settings.MinimizeToTray;
            RunAtStartupCheck.IsChecked = _settings.RunAtStartup;

            HardwareAccelerationCheck.IsChecked = _settings.HardwareAccelerationEnabled;
            ReduceActivityWhenMinimizedCheck.IsChecked = _settings.ReduceActivityWhenMinimized;
            CacheCapText.Text = _settings.CacheSizeCapMB.ToString();
            CleanupDaysText.Text = _settings.PeriodicCleanupDays.ToString();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            _settings.EnablePasswordAutosave = PasswordAutosaveCheck.IsChecked == true;
            _settings.EnableGeneralAutofill = GeneralAutofillCheck.IsChecked == true;
            _settings.ClearBrowsingDataOnExit = ClearBrowsingDataOnExitCheck.IsChecked == true;
            _settings.DefaultDownloadFolder = DownloadFolderText.Text;
            _settings.AskWhereToSaveDownloads = AskWhereToSaveCheck.IsChecked == true;
            _settings.OpenFolderWhenDone = OpenFolderWhenDoneCheck.IsChecked == true;

            _settings.Theme = AppTheme.Dark;
            _settings.UserAgent = UserAgentCombo.SelectedIndex == 1 ? UserAgentMode.Mobile : UserAgentMode.Desktop;
            _settings.DefaultContextMenuEnabled = DefaultContextMenuCheck.IsChecked == true;
            _settings.ResizableWindow = ResizableWindowCheck.IsChecked == true;
            _settings.MinimizeToTray = MinimizeToTrayCheck.IsChecked == true;
            _settings.RunAtStartup = RunAtStartupCheck.IsChecked == true;

            _settings.HardwareAccelerationEnabled = HardwareAccelerationCheck.IsChecked == true;
            _settings.ReduceActivityWhenMinimized = ReduceActivityWhenMinimizedCheck.IsChecked == true;
            if (int.TryParse(CacheCapText.Text, out var cap)) _settings.CacheSizeCapMB = Math.Max(64, Math.Min(4096, cap));
            if (int.TryParse(CleanupDaysText.Text, out var days)) _settings.PeriodicCleanupDays = Math.Max(1, Math.Min(180, days));

            if (!_settings.Save())
            {
                SaveHint.Text = "Settings could not be saved. Check access to your Local AppData folder.";
                return;
            }

            // Apply selected settings to main window immediately where possible
            try { _main.ApplySettings(_settings); } catch { }

            bool hardwareAccelerationChanged =
                _settings.HardwareAccelerationEnabled != _hardwareAccelerationEnabledAtOpen;
            if (hardwareAccelerationChanged)
            {
                var restart = System.Windows.MessageBox.Show(
                    this,
                    "The hardware acceleration change will take effect after ChatGPT Desktop restarts. Restart now?",
                    "Restart required",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (restart == MessageBoxResult.Yes)
                {
                    DialogResult = true;
                    Close();
                    _main.RestartApplication();
                    return;
                }
            }

            DialogResult = true;
            Close();
        }

        // PIN features removed

        // Removed: Clear cookies, Reset profile, Sign out — consolidated to Clear cache and Clear all data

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

        private async void ClearCacheNow_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is Button button) button.IsEnabled = false;
                SaveHint.Text = "Clearing temporary browser data…";
                await _main.WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.DiskCache |
                    CoreWebView2BrowsingDataKinds.CacheStorage);
                SaveHint.Text = "Cache cleared.";
                if (sender is Button completedButton) completedButton.IsEnabled = true;
            }
            catch
            {
                SaveHint.Text = "The cache could not be cleared right now.";
                if (sender is Button button) button.IsEnabled = true;
            }
        }

        private async void ClearAllDataNow_Click(object sender, RoutedEventArgs e)
        {
            if (System.Windows.MessageBox.Show(
                    this,
                    "This will remove cookies, saved sessions, permissions, and cached site data. You will need to sign in again. Continue?",
                    "Clear all browsing data",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                if (sender is Button button) button.IsEnabled = false;
                SaveHint.Text = "Clearing all browsing data…";
                await _main.WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.AllProfile);
                SaveHint.Text = "All browsing data cleared.";
                if (sender is Button completedButton) completedButton.IsEnabled = true;
            }
            catch
            {
                SaveHint.Text = "Browsing data could not be cleared right now.";
                if (sender is Button button) button.IsEnabled = true;
            }
        }
    }
}
