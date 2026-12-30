using System;
using System.Windows.Media;

namespace MacBootCampBattery
{
    public enum TrayIconStyle
    {
        Ring = 0,       // Apple Watch 圓環 + 大數字
        MinimalBar = 1, // 極簡大字 + 底部光條
        Capsule = 2     // iOS 風格滿版柔和電池膠囊
    }

    /// <summary>
    /// Centralized macOS Sonoma Dark Mode palette, sizing, and default presets.
    /// Edit this file and run build.bat to restyle the entire app in seconds.
    /// </summary>
    public static class Theme
    {
        // --- macOS Sonoma Dark Surface Palette ---
        public const string WindowBgHex      = "#FC1C1C1E";  // Rich dark charcoal (zero background bleed-through)
        public const string WindowBorderHex  = "#38FFFFFF";  // Subtle frosted edge
        public const string CardBgHex        = "#14FFFFFF";  // Inner card surface
        public const string CardBorderHex    = "#20FFFFFF";  // Inner card border
        public const string CardHoverHex     = "#2AFFFFFF";  // Hover fill
        public const string DividerHex       = "#1CFFFFFF";  // Divider line
        public const string SegBgHex         = "#1AFFFFFF";  // Segmented control track
        public const string SegActiveHex     = "#36FFFFFF";  // Active tab pill

        // --- Typography Colors ---
        public const string TextPrimaryHex   = "#F5F5F7";
        public const string TextSecondaryHex = "#A1A1A6";
        public const string TextMutedHex     = "#787880";

        // --- Apple System Semantic Accents ---
        public const string AppleBlueHex     = "#0A84FF";  // Controls / discharging
        public const string AppleGreenHex    = "#30D158";  // AC pass-through / limit reached
        public const string AppleAmberHex    = "#FF9F0A";  // Charging
        public const string AppleRedHex      = "#FF453A";  // Paused / overheat / low battery
        public const string ApplePurpleHex   = "#BF5AF2";  // Maintenance / calibration
        public const string TrackBgHex       = "#33FFFFFF";

        // --- Layout & Fonts ---
        public const double WindowWidth      = 396.0;
        public const double CornerRadiusMain = 18.0;
        public const double CornerRadiusCard = 13.0;
        public const string FontFamilyName   = "Microsoft JhengHei UI, Segoe UI";
        public const string MonoFontFamily   = "Segoe UI, Microsoft JhengHei UI";

        // --- Default Presets ---
        public static readonly int[] PresetLimits = new int[] { 50, 60, 80, 100 };
        public static readonly int[] HeatThresholds = new int[] { 38, 40, 42, 45 };
        public static readonly int[] MaintenanceCycles = new int[] { 14, 30, 0 }; // 0 = off
        public const int PollIntervalSeconds = 3;

        private static readonly BrushConverter Converter = new BrushConverter();

        public static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)Converter.ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        public static Color ColorFromHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
    }
}
