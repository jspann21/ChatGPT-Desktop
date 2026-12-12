using System;
using System.IO;
using System.Text.Json;
using System.Threading;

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

    public sealed record AppSettings
    {
        internal const int CurrentSettingsVersion = 2;
        internal const int MinCacheSizeMB = 64, MaxCacheSizeMB = 4096;
        internal const int MinCheckDays = 1, MaxCheckDays = 180;

        public int SettingsVersion { get; set; } = CurrentSettingsVersion;
        public bool EnablePasswordAutosave { get; set; }
        public bool EnableGeneralAutofill { get; set; }
        public bool ClearBrowsingDataOnExit { get; set; }

        public bool AskWhereToSaveDownloads { get; set; } = true;
        public string DefaultDownloadFolder { get; set; } = UserDownloadsFolder;
        public bool OpenFolderWhenDone { get; set; }

        // Retain the legacy appearance fields when reading and rewriting older settings.
        public AppTheme Theme { get; set; } = AppTheme.Dark;
        public string? AccentColorHex { get; set; }
        public bool CompactDensity { get; set; }

        public UserAgentMode UserAgent { get; set; } = UserAgentMode.Desktop;

        public double ZoomFactor { get; set; } = 1.0;
        public double ZoomStep { get; set; } = 0.1;
        public bool KeyboardZoomEnabled { get; set; } = true;
        public bool PinchZoomEnabled { get; set; } = true;

        public bool DefaultContextMenuEnabled { get; set; }
        public bool CustomZoomMenuEnabled { get; set; } = true;

        public bool ResizableWindow { get; set; } = true;
        public bool MinimizeToTray { get; set; }
        public bool RunAtStartup { get; set; }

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

        internal static AppSettings LoadOrDefault(AppSettings fallback) =>
            LoadFromFile(SettingsFilePath, secureDirectory: true, fallback);

        internal static AppSettings LoadFromFile(string settingsFilePath) =>
            LoadFromFile(settingsFilePath, secureDirectory: false);

        private static AppSettings LoadFromFile(string settingsFilePath, bool secureDirectory, AppSettings? fallback = null)
        {
            try
            {
                EnsureSettingsDirectory(settingsFilePath, secureDirectory);
                return ReadSettings(settingsFilePath, fallback);
            }
            catch { return fallback ?? new AppSettings(); }
        }

        private static AppSettings ReadSettings(string path, AppSettings? fallback = null)
        {
            if (SettingsFile.Read(path) is not string json) return fallback ?? new AppSettings();
            try
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded == null) return fallback ?? new AppSettings();
                // A missing version must still receive migrations despite the property initializer.
                loaded.SettingsVersion = GetStoredSettingsVersion(json);
                loaded.Normalize(applyMigrations: true);
                return loaded;
            }
            catch (JsonException) { return fallback ?? new AppSettings(); }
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

        // Each window runs in its own process. Keep the read, edit and replacement together
        // so a zoom change or cleanup cannot roll back preferences saved by a different window.
        internal static AppSettings? Update(Action<AppSettings> edit) =>
            UpdateFile(SettingsFilePath, secureDirectory: true, current =>
            {
                edit(current);
                return current;
            });

        private static AppSettings? UpdateFile(string path, bool secureDirectory, Func<AppSettings, AppSettings> edit)
        {
            try
            {
                using var mutex = new Mutex("ChatGPTDesktop.AppSettings",
                    new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
                try
                {
                    if (!mutex.WaitOne(TimeSpan.FromSeconds(2))) return null;
                }
                catch (AbandonedMutexException)
                {
                    // The previous owner exited. We now own the lock and can read the last atomic write.
                }

                try
                {
                    EnsureSettingsDirectory(path, secureDirectory);
                    var current = edit(ReadSettings(path));
                    current.Normalize(applyMigrations: false);
                    SettingsFile.Write(path, JsonSerializer.Serialize(current, WriteOptions));
                    return current;
                }
                finally { mutex.ReleaseMutex(); }
            }
            catch { return null; }
        }

        internal void ApplyEditsTo(AppSettings current, AppSettings original)
        {
            // Only controls changed since the dialog opened should win over concurrent edits.
            if (EnablePasswordAutosave != original.EnablePasswordAutosave) current.EnablePasswordAutosave = EnablePasswordAutosave;
            if (EnableGeneralAutofill != original.EnableGeneralAutofill) current.EnableGeneralAutofill = EnableGeneralAutofill;
            if (ClearBrowsingDataOnExit != original.ClearBrowsingDataOnExit) current.ClearBrowsingDataOnExit = ClearBrowsingDataOnExit;
            if (DefaultDownloadFolder != original.DefaultDownloadFolder) current.DefaultDownloadFolder = DefaultDownloadFolder;
            if (AskWhereToSaveDownloads != original.AskWhereToSaveDownloads) current.AskWhereToSaveDownloads = AskWhereToSaveDownloads;
            if (OpenFolderWhenDone != original.OpenFolderWhenDone) current.OpenFolderWhenDone = OpenFolderWhenDone;
            if (UserAgent != original.UserAgent) current.UserAgent = UserAgent;
            if (ZoomFactor != original.ZoomFactor) current.ZoomFactor = ZoomFactor;
            if (KeyboardZoomEnabled != original.KeyboardZoomEnabled) current.KeyboardZoomEnabled = KeyboardZoomEnabled;
            if (PinchZoomEnabled != original.PinchZoomEnabled) current.PinchZoomEnabled = PinchZoomEnabled;
            if (DefaultContextMenuEnabled != original.DefaultContextMenuEnabled) current.DefaultContextMenuEnabled = DefaultContextMenuEnabled;
            if (CustomZoomMenuEnabled != original.CustomZoomMenuEnabled) current.CustomZoomMenuEnabled = CustomZoomMenuEnabled;
            if (ResizableWindow != original.ResizableWindow) current.ResizableWindow = ResizableWindow;
            if (MinimizeToTray != original.MinimizeToTray) current.MinimizeToTray = MinimizeToTray;
            if (RunAtStartup != original.RunAtStartup) current.RunAtStartup = RunAtStartup;
            if (HardwareAccelerationEnabled != original.HardwareAccelerationEnabled) current.HardwareAccelerationEnabled = HardwareAccelerationEnabled;
            if (ReduceActivityWhenMinimized != original.ReduceActivityWhenMinimized) current.ReduceActivityWhenMinimized = ReduceActivityWhenMinimized;
            if (CacheSizeCapMB != original.CacheSizeCapMB)
            {
                current.CacheSizeCapMB = CacheSizeCapMB;
                current.LastCleanupUtc = null;
            }
            if (PeriodicCleanupDays != original.PeriodicCleanupDays) current.PeriodicCleanupDays = PeriodicCleanupDays;
        }

        public bool Save() => UpdateFile(SettingsFilePath, secureDirectory: true, _ => this) != null;

        internal bool SaveToFile(string settingsFilePath) =>
            UpdateFile(settingsFilePath, secureDirectory: false, _ => this) != null;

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

        internal static double ClampZoom(double value) =>
            double.IsFinite(value) ? Math.Clamp(value, 0.5, 3.0) : 1.0;

        internal static string UserDownloadsFolder { get; } = FindDownloadsFolder();

        private static string FindDownloadsFolder()
        {
            // Windows lets users move Downloads to a different folder or drive.
            try
            {
                if (NormalizeDownloadFolder(Windows.Storage.UserDataPaths.GetDefault()?.Downloads) is string folder)
                    return folder;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException
                or InvalidOperationException or IOException or NotSupportedException)
            {
                // The shell can be unavailable during sign-in.
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        internal static string? NormalizeDownloadFolder(string? input) => NormalizeDownloadFolder(input, out _);

        internal static string? NormalizeDownloadFolder(string? input, out string problem)
        {
            problem = "Enter a full folder path or choose Browse.";
            string? folder = input?.Trim();
            if (string.IsNullOrEmpty(folder) || !Path.IsPathFullyQualified(folder) ||
                folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;

            // GetPathRoot includes the server and share. Validate those names too,
            // while allowing the question mark and drive colon in extended paths.
            string path = folder.Replace('/', '\\');
            bool extended = path.StartsWith(@"\\?\", StringComparison.Ordinal);
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) path = @"\\" + path[8..];
            else if (extended) path = path[4..];
            if (path.StartsWith(@"\\", StringComparison.Ordinal))
            {
                string[] parts = path[2..].Split('\\', 3);
                if (parts.Length < 2 || parts[0] is "" or "." or ".." || parts[1] is "" or "." or "..") return null;
                if (parts[0].AsSpan().ContainsAny('*', '?', ':') || parts[1].AsSpan().ContainsAny('*', '?', ':')) return null;
                path = parts.Length > 2 ? parts[2] : string.Empty;
            }
            else if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\')
            {
                path = path[3..];
            }
            else return null;

            foreach (string part in path.Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!extended && part is "." or "..") continue;
                if (part.AsSpan().ContainsAny('*', '?', ':') || part.EndsWith('.') || part.EndsWith(' '))
                {
                    problem = "Remove wildcard characters, extra colons and trailing dots or spaces from folder names.";
                    return null;
                }
                if (WebSecurityPolicy.IsReservedWindowsName(part))
                {
                    problem = "Choose a different folder name. Windows reserves names such as AUX, CON and NUL.";
                    return null;
                }
            }

            try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            {
                return null;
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
            if (!Enum.IsDefined(UserAgent)) UserAgent = UserAgentMode.Desktop;
            CacheSizeCapMB = Math.Clamp(CacheSizeCapMB, MinCacheSizeMB, MaxCacheSizeMB);
            PeriodicCleanupDays = Math.Clamp(PeriodicCleanupDays, MinCheckDays, MaxCheckDays);
            ZoomFactor = ClampZoom(ZoomFactor);
            ZoomStep = double.IsFinite(ZoomStep) ? Math.Clamp(ZoomStep, 0.05, 0.5) : 0.1;

            // A malformed or relative path must never route automatic downloads into
            // the process working directory or another folder the user did not select.
            string? folder = NormalizeDownloadFolder(DefaultDownloadFolder);
            if (folder == null) AskWhereToSaveDownloads = true;
            DefaultDownloadFolder = folder ?? UserDownloadsFolder;
        }
    }
}
