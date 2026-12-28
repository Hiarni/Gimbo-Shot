using System.Globalization;

namespace GimboShot;

/// <summary>Deutsch oder Englisch: nach Windows oder wie in den Einstellungen gewählt.</summary>
public static class L
{
    private static readonly CultureInfo Windows = CultureInfo.CurrentUICulture;
    private static bool _de = Windows.TwoLetterISOLanguageName == "de";

    /// <param name="language">„de“, „en“ oder leer für die Windows-Sprache.</param>
    public static void Use(string language) => _de = language switch
    {
        "de" => true,
        "en" => false,
        _ => Windows.TwoLetterISOLanguageName == "de",
    };

    public static string T(string de, string en) => _de ? de : en;
}
