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
        internal const int CurrentSettingsVersion = 2;
        private const long MaximumSettingsFileBytes = 1024 * 1024;

        public int SettingsVersion { get; set; } = CurrentSettingsVersion;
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

        public static AppSettings Load() => LoadFromFile(SettingsFilePath, secureDirectory: true);

        internal AppSettings Copy() => (AppSettings)MemberwiseClone();

        internal static AppSettings LoadFromFile(string settingsFilePath) =>
            LoadFromFile(settingsFilePath, secureDirectory: false);

        private static AppSettings LoadFromFile(string settingsFilePath, bool secureDirectory)
        {
            try
            {
                EnsureSettingsDirectory(settingsFilePath, secureDirectory);
                if (File.Exists(settingsFilePath))
                {
                    if (new FileInfo(settingsFilePath).Length > MaximumSettingsFileBytes)
                    {
                        return new AppSettings();
                    }

                    var json = File.ReadAllText(settingsFilePath);
                    int storedSettingsVersion = GetStoredSettingsVersion(json);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                    if (loaded != null)
                    {
                        // Property initializers provide current defaults for new settings. Restore the
                        // serialized schema version so missing/legacy files still receive migrations.
                        loaded.SettingsVersion = storedSettingsVersion;
                        loaded.Normalize(applyMigrations: true);
                        return loaded;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        private static int GetStoredSettingsVersion(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty(nameof(SettingsVersion), out JsonElement versionElement) &&
                   versionElement.TryGetInt32(out int version)
                ? version
                : 0;
        }

        public bool Save() => SaveToFile(SettingsFilePath, secureDirectory: true);

        internal bool SaveToFile(string settingsFilePath) =>
            SaveToFile(settingsFilePath, secureDirectory: false);

        private bool SaveToFile(string settingsFilePath, bool secureDirectory)
        {
            try
            {
                Normalize(applyMigrations: false);
                EnsureSettingsDirectory(settingsFilePath, secureDirectory);
                var json = JsonSerializer.Serialize(this, WriteOptions);
                if (File.Exists(settingsFilePath) && File.ReadAllText(settingsFilePath) == json)
                {
                    return true;
                }

                string temporaryPath = settingsFilePath + ".tmp";
                File.WriteAllText(temporaryPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                File.Move(temporaryPath, settingsFilePath, overwrite: true);
                return true;
            }
            catch { return false; }
        }

        private static void EnsureSettingsDirectory(string settingsFilePath, bool secureDirectory)
        {
            string directoryPath = Path.GetDirectoryName(settingsFilePath)
                ?? throw new ArgumentException("A settings directory is required.", nameof(settingsFilePath));

            if (secureDirectory)
            {
                LocalDataSecurity.EnsurePrivateDirectory(directoryPath);
            }
            else
            {
                Directory.CreateDirectory(directoryPath);
            }
        }

        private void Normalize(bool applyMigrations)
        {
            // Version 1 enabled credential and form retention by default. Migrate to least-privilege defaults.
            if (applyMigrations && SettingsVersion < CurrentSettingsVersion)
            {
                EnablePasswordAutosave = false;
                EnableGeneralAutofill = false;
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
