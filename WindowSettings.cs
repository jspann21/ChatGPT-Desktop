using System;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace ChatGPTDesktop
{
    public class WindowSettings
    {
        private const double MinimumSavedWidth = 320;
        private const double MinimumSavedHeight = 300;

        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public WindowState WindowState { get; set; }
        public bool IsTopmost { get; set; }

        private static readonly string SettingsFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChatGPTDesktop",
            "window_settings.json");
        private static readonly string SettingsDirectoryPath = Path.GetDirectoryName(SettingsFilePath)!;
        private static readonly JsonSerializerOptions WriteOptions = new()
        {
            WriteIndented = true
        };

        public static WindowSettings? Load()
        {
            try
            {
                LocalDataSecurity.EnsurePrivateDirectory(SettingsDirectoryPath);
                if (SettingsFile.Read(SettingsFilePath) is string json)
                {
                    var settings = JsonSerializer.Deserialize<WindowSettings>(json);
                    
                    // Reject minimized metrics, corrupt values, and fully off-screen windows.
                    if (settings != null && IsValidBounds(settings))
                    {
                        return settings;
                    }
                }
            }
            catch (Exception)
            {
                // If there's any error reading the settings, return null to use defaults
            }

            return null;
        }

        public static void Save(WindowSettings settings)
        {
            try
            {
                if (!IsValidBounds(settings)) return;

                LocalDataSecurity.EnsurePrivateDirectory(SettingsDirectoryPath);

                SettingsFile.Write(SettingsFilePath, JsonSerializer.Serialize(settings, WriteOptions));
            }
            catch (Exception)
            {
                // If there's any error saving the settings, just ignore it
            }
        }

        public static bool IsValidSize(double width, double height)
        {
            return double.IsFinite(width) && double.IsFinite(height) &&
                   width >= MinimumSavedWidth && height >= MinimumSavedHeight;
        }

        private static bool IsValidBounds(WindowSettings settings)
        {
            if (!double.IsFinite(settings.Left) || !double.IsFinite(settings.Top) ||
                !IsValidSize(settings.Width, settings.Height))
            {
                return false;
            }

            if (settings.WindowState != WindowState.Normal &&
                settings.WindowState != WindowState.Maximized)
            {
                return false;
            }

            // Window coordinates and SystemParameters are both WPF device-independent pixels.
            var virtualScreen = new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
            var windowBounds = new Rect(settings.Left, settings.Top, settings.Width, settings.Height);
            Rect visibleBounds = Rect.Intersect(virtualScreen, windowBounds);

            // Keep enough of the title area reachable to recover a partly off-screen window.
            return !visibleBounds.IsEmpty && visibleBounds.Width >= 32 && visibleBounds.Height >= 32;
        }
    }
}
