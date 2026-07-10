using System.Text;
using ChatGPTDesktop;
using Xunit;

namespace ChatGPTDesktop.SecurityTests;

public sealed class AppSettingsPersistenceTests : IDisposable
{
    private readonly string _temporaryDirectory = Path.Combine(
        Path.GetTempPath(),
        $"ChatGPTDesktop.SettingsTests.{Guid.NewGuid():N}");

    [Fact]
    public void Settings_RoundTrip_AllPersistedValues()
    {
        string settingsPath = GetSettingsPath();
        var cleanupTime = new DateTime(2026, 7, 10, 12, 34, 56, DateTimeKind.Utc);
        var expected = new AppSettings
        {
            EnablePasswordAutosave = true,
            EnableGeneralAutofill = true,
            ClearBrowsingDataOnExit = true,
            AskWhereToSaveDownloads = false,
            DefaultDownloadFolder = Path.Combine(_temporaryDirectory, "downloads"),
            OpenFolderWhenDone = true,
            Theme = AppTheme.Light,
            AccentColorHex = "#10A37F",
            CompactDensity = true,
            UserAgent = UserAgentMode.Mobile,
            ZoomFactor = 1.35,
            ZoomStep = 0.2,
            KeyboardZoomEnabled = false,
            PinchZoomEnabled = false,
            DefaultContextMenuEnabled = true,
            CustomZoomMenuEnabled = false,
            ResizableWindow = false,
            MinimizeToTray = true,
            RunAtStartup = true,
            HardwareAccelerationEnabled = false,
            ReduceActivityWhenMinimized = false,
            CacheSizeCapMB = 768,
            PeriodicCleanupDays = 14,
            LastCleanupUtc = cleanupTime
        };

        Assert.Equal(AppSettings.CurrentSettingsVersion, expected.SettingsVersion);
        Assert.True(expected.SaveToFile(settingsPath));

        AppSettings actual = AppSettings.LoadFromFile(settingsPath);

        Assert.Equal(expected.SettingsVersion, actual.SettingsVersion);
        Assert.Equal(expected.EnablePasswordAutosave, actual.EnablePasswordAutosave);
        Assert.Equal(expected.EnableGeneralAutofill, actual.EnableGeneralAutofill);
        Assert.Equal(expected.ClearBrowsingDataOnExit, actual.ClearBrowsingDataOnExit);
        Assert.Equal(expected.AskWhereToSaveDownloads, actual.AskWhereToSaveDownloads);
        Assert.Equal(Path.GetFullPath(expected.DefaultDownloadFolder), actual.DefaultDownloadFolder);
        Assert.Equal(expected.OpenFolderWhenDone, actual.OpenFolderWhenDone);
        Assert.Equal(expected.Theme, actual.Theme);
        Assert.Equal(expected.AccentColorHex, actual.AccentColorHex);
        Assert.Equal(expected.CompactDensity, actual.CompactDensity);
        Assert.Equal(expected.UserAgent, actual.UserAgent);
        Assert.Equal(expected.ZoomFactor, actual.ZoomFactor);
        Assert.Equal(expected.ZoomStep, actual.ZoomStep);
        Assert.Equal(expected.KeyboardZoomEnabled, actual.KeyboardZoomEnabled);
        Assert.Equal(expected.PinchZoomEnabled, actual.PinchZoomEnabled);
        Assert.Equal(expected.DefaultContextMenuEnabled, actual.DefaultContextMenuEnabled);
        Assert.Equal(expected.CustomZoomMenuEnabled, actual.CustomZoomMenuEnabled);
        Assert.Equal(expected.ResizableWindow, actual.ResizableWindow);
        Assert.Equal(expected.MinimizeToTray, actual.MinimizeToTray);
        Assert.Equal(expected.RunAtStartup, actual.RunAtStartup);
        Assert.Equal(expected.HardwareAccelerationEnabled, actual.HardwareAccelerationEnabled);
        Assert.Equal(expected.ReduceActivityWhenMinimized, actual.ReduceActivityWhenMinimized);
        Assert.Equal(expected.CacheSizeCapMB, actual.CacheSizeCapMB);
        Assert.Equal(expected.PeriodicCleanupDays, actual.PeriodicCleanupDays);
        Assert.Equal(cleanupTime, actual.LastCleanupUtc);
    }

    [Fact]
    public void LegacyMigration_PreservesUserChoicesAndZoom()
    {
        string settingsPath = GetSettingsPath();
        Directory.CreateDirectory(_temporaryDirectory);
        File.WriteAllText(settingsPath, """
            {
              "SettingsVersion": 1,
              "EnablePasswordAutosave": true,
              "EnableGeneralAutofill": true,
              "AskWhereToSaveDownloads": false,
              "DefaultContextMenuEnabled": true,
              "ZoomFactor": 1.4
            }
            """, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        AppSettings actual = AppSettings.LoadFromFile(settingsPath);

        Assert.Equal(AppSettings.CurrentSettingsVersion, actual.SettingsVersion);
        Assert.False(actual.EnablePasswordAutosave);
        Assert.False(actual.EnableGeneralAutofill);
        Assert.False(actual.AskWhereToSaveDownloads);
        Assert.True(actual.DefaultContextMenuEnabled);
        Assert.Equal(1.4, actual.ZoomFactor);
    }

    [Fact]
    public void LegacyFileWithoutVersion_StillReceivesCredentialMigration()
    {
        string settingsPath = GetSettingsPath();
        Directory.CreateDirectory(_temporaryDirectory);
        File.WriteAllText(settingsPath, """
            {
              "EnablePasswordAutosave": true,
              "EnableGeneralAutofill": true,
              "DefaultContextMenuEnabled": true,
              "ZoomFactor": 0.9
            }
            """, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        AppSettings actual = AppSettings.LoadFromFile(settingsPath);

        Assert.Equal(AppSettings.CurrentSettingsVersion, actual.SettingsVersion);
        Assert.False(actual.EnablePasswordAutosave);
        Assert.False(actual.EnableGeneralAutofill);
        Assert.True(actual.DefaultContextMenuEnabled);
        Assert.Equal(0.9, actual.ZoomFactor);
    }

    private string GetSettingsPath() => Path.Combine(_temporaryDirectory, "app_settings.json");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_temporaryDirectory))
            {
                Directory.Delete(_temporaryDirectory, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup for isolated test data.
        }
    }
}
