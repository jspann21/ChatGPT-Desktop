using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using Screen = System.Windows.Forms.Screen;

namespace ChatGPTDesktop
{
    public class WindowSettings
    {
        private const double MinimumSavedWidth = 320;
        private const double MinimumSavedHeight = 300;
        private const double TitleBarHeight = 38;
        private const double CaptionButtonsWidth = 174;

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
                    
                    if (settings != null && HasValidMetrics(settings))
                    {
                        if (!HasReachableTitleBar(settings)) settings.CenterInWorkArea(SystemParameters.WorkArea);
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
                if (!HasValidMetrics(settings) || !HasReachableTitleBar(settings)) return;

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

        private static bool HasValidMetrics(WindowSettings settings) =>
            double.IsFinite(settings.Left) && double.IsFinite(settings.Top) &&
            IsValidSize(settings.Width, settings.Height) &&
            settings.WindowState is WindowState.Normal or WindowState.Maximized;

        private static bool HasReachableTitleBar(WindowSettings settings)
        {
            // The virtual desktop can include gaps between displays. Require a draggable
            // part of the caption on one real monitor, excluding the buttons on the right.
            var caption = new Rect(settings.Left, settings.Top, settings.Width - CaptionButtonsWidth, TitleBarHeight);
            return Screen.AllScreens.Any(screen =>
            {
                Rect visible = Rect.Intersect(GetWorkArea(screen), caption);
                return visible.Width >= 32 && visible.Height >= 20;
            });
        }

        internal static Rect GetWorkArea(Screen screen)
        {
            // Screen uses device pixels. WPF uses system-DPI-adjusted desktop coordinates.
            if (Screen.PrimaryScreen is not { } primary) return SystemParameters.WorkArea;
            double scale = SystemParameters.PrimaryScreenWidth / primary.Bounds.Width;
            var area = screen.WorkingArea;
            return new Rect(area.Left * scale, area.Top * scale, area.Width * scale, area.Height * scale);
        }

        private void CenterInWorkArea(Rect area)
        {
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
            Left = area.Left + (area.Width - Width) / 2;
            Top = area.Top + (area.Height - Height) / 2;
        }
    }
}
