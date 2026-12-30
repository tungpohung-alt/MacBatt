using System;
using System.Globalization;

namespace MacBatt
{
    /// <summary>
    /// Lightweight bilingual localization helper (Traditional Chinese / English).
    /// Auto-detects Windows UI culture on startup; supports live toggling at runtime.
    /// </summary>
    public static class L10n
    {
        public static bool IsEnglish { get; private set; }

        public static string CurrentCode
        {
            get { return IsEnglish ? "en" : "zh"; }
        }

        public static void SetLanguage(string lang)
        {
            if (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
            {
                IsEnglish = true;
            }
            else if (string.Equals(lang, "zh", StringComparison.OrdinalIgnoreCase))
            {
                IsEnglish = false;
            }
            else
            {
                string ui = CultureInfo.CurrentUICulture.Name;
                IsEnglish = !ui.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
        }

        public static string T(string zh, string en)
        {
            return IsEnglish ? en : zh;
        }
    }
}
