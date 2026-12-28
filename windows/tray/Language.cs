using System.Globalization;

namespace XmlPrintBridge
{
    /// <summary>Every visible text is written in English and Spanish where it is used. The log is in English.</summary>
    static class Language
    {
        public static bool Spanish { get; private set; }

        /// <summary>Uses the saved choice, or the display language of Windows.</summary>
        public static void Use(string saved) =>
            Spanish = (saved == "es" || saved == "en" ? saved : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "es";

        public static string T(string english, string spanish) => Spanish ? spanish : english;
    }
}
