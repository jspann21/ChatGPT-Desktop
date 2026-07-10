using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ChatGPTDesktop
{
    public enum AppTheme
    {
        System,
        Dark,
        Light
    }

    public enum UserAgentMode
    {
        Desktop,
        Mobile
    }

    public class AppSettings
    {
        private const int CurrentSettingsVersion = 2;
        private const long MaximumSettingsFileBytes = 1024 * 1024;

        public int SettingsVersion { get; set; }
        public bool EnablePasswordAutosave { get; set; } = false;
        public bool EnableGeneralAutofill { get; set; } = false;
        public bool ClearBrowsingDataOnExit { get; set; } = false;
        // PIN settings removed per design update

        public bool AskWhereToSaveDownloads { get; set; } = true;
        public string DefaultDownloadFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        public bool OpenFolderWhenDone { get; set; } = false;

        public AppTheme Theme { get; set; } = AppTheme.Dark;
        public string? AccentColorHex { get; set; }
        public bool CompactDensity { get; set; } = false;

        public UserAgentMode UserAgent { get; set; } = UserAgentMode.Desktop;

        public double ZoomFactor { get; set; } = 1.0;
        public double ZoomStep { get; set; } = 0.1;
        public bool KeyboardZoomEnabled { get; set; } = true;
        public bool PinchZoomEnabled { get; set; } = true;

        public bool DefaultContextMenuEnabled { get; set; } = false;
        public bool CustomZoomMenuEnabled { get; set; } = true;

        public bool ResizableWindow { get; set; } = true;
        public bool MinimizeToTray { get; set; } = false;
        public bool RunAtStartup { get; set; } = false;

        // Applied when the WebView2 browser process is created; changing it requires an app restart.
        public bool HardwareAccelerationEnabled { get; set; } = true;
        public bool ReduceActivityWhenMinimized { get; set; } = true;

        public int CacheSizeCapMB { get; set; } = 512; // soft cap
        public int PeriodicCleanupDays { get; set; } = 30;
        public DateTime? LastCleanupUtc { get; set; }

        private static readonly string SettingsDirectoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatGPTDesktop");
        private static readonly string SettingsFilePath = Path.Combine(SettingsDirectoryPath, "app_settings.json");
        private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

        public static AppSettings Load()
        {
            try
            {
                LocalDataSecurity.EnsurePrivateDirectory(SettingsDirectoryPath);
                if (File.Exists(SettingsFilePath))
                {
                    if (new FileInfo(SettingsFilePath).Length > MaximumSettingsFileBytes)
                    {
                        return new AppSettings();
                    }

                    var json = File.ReadAllText(SettingsFilePath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                    if (loaded != null)
                    {
                        loaded.Normalize();
                        return loaded;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public bool Save()
        {
            try
            {
                Normalize();
                LocalDataSecurity.EnsurePrivateDirectory(SettingsDirectoryPath);
                var json = JsonSerializer.Serialize(this, WriteOptions);
                if (File.Exists(SettingsFilePath) && File.ReadAllText(SettingsFilePath) == json)
                {
                    return true;
                }

                string temporaryPath = SettingsFilePath + ".tmp";
                File.WriteAllText(temporaryPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                File.Move(temporaryPath, SettingsFilePath, overwrite: true);
                return true;
            }
            catch { return false; }
        }

        private void Normalize()
        {
            // Version 1 enabled credential and form retention by default. Migrate to least-privilege defaults.
            if (SettingsVersion < CurrentSettingsVersion)
            {
                EnablePasswordAutosave = false;
                EnableGeneralAutofill = false;
                DefaultContextMenuEnabled = false;
                AskWhereToSaveDownloads = true;
            }

            SettingsVersion = CurrentSettingsVersion;
            CacheSizeCapMB = Math.Clamp(CacheSizeCapMB, 64, 4096);
            PeriodicCleanupDays = Math.Clamp(PeriodicCleanupDays, 1, 180);
            ZoomFactor = double.IsFinite(ZoomFactor) ? Math.Clamp(ZoomFactor, 0.5, 3.0) : 1.0;
            ZoomStep = double.IsFinite(ZoomStep) ? Math.Clamp(ZoomStep, 0.05, 0.5) : 0.1;

            try
            {
                DefaultDownloadFolder = Path.GetFullPath(DefaultDownloadFolder);
            }
            catch
            {
                DefaultDownloadFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
        }
    }
}
