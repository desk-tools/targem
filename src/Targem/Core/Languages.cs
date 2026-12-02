namespace Targem.Core;

public sealed record LanguageInfo(string Code, string HebrewName, bool IsRtl)
{
    public override string ToString() => HebrewName;
}

public static class Languages
{
    public const string Auto = "auto";

    public static readonly IReadOnlyList<LanguageInfo> All =
    [
        new("he", "עברית", true),
        new("en", "אנגלית", false),
        new("ar", "ערבית", true),
        new("yi", "יידיש", true),
        new("ru", "רוסית", false),
        new("uk", "אוקראינית", false),
        new("fr", "צרפתית", false),
        new("es", "ספרדית", false),
        new("de", "גרמנית", false),
        new("it", "איטלקית", false),
        new("pt", "פורטוגזית", false),
        new("nl", "הולנדית", false),
        new("pl", "פולנית", false),
        new("hu", "הונגרית", false),
        new("ro", "רומנית", false),
        new("tr", "טורקית", false),
        new("fa", "פרסית", true),
        new("am", "אמהרית", false),
        new("zh", "סינית", false),
        new("ja", "יפנית", false),
        new("ko", "קוריאנית", false),
    ];

    public static LanguageInfo? Find(string? code)
    {
        var c = Normalize(code);
        return c is null ? null : All.FirstOrDefault(l => l.Code == c);
    }

    public static string NameOf(string? code)
    {
        if (string.IsNullOrEmpty(code) || code == Auto) return "זיהוי אוטומטי";
        return Find(code)?.HebrewName ?? code;
    }

    public static bool IsRtl(string? code) => Find(code)?.IsRtl ?? false;

    /// <summary>"iw" → "he", "zh-CN" → "zh", "EN-US" → "en".</summary>
    public static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var c = code.Trim().ToLowerInvariant();
        int dash = c.IndexOfAny(['-', '_']);
        if (dash > 0) c = c[..dash];
        return c switch
        {
            "iw" => "he",
            "ji" => "yi",
            _ => c,
        };
    }

    /// <summary>
    /// Cheap local script check, used to decide on reverse translation before
    /// calling an engine. Returns the language whose script dominates the text,
    /// or null when the script does not identify a single language.
    /// </summary>
    public static string? GuessByScript(string text)
    {
        int hebrew = 0, arabic = 0, cyrillic = 0, latin = 0;
        foreach (var ch in text)
        {
            if (ch >= '֐' && ch <= '׿') hebrew++;
            else if (ch >= '؀' && ch <= 'ۿ') arabic++;
            else if (ch >= 'Ѐ' && ch <= 'ӿ') cyrillic++;
            else if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z')) latin++;
        }
        int max = Math.Max(Math.Max(hebrew, arabic), Math.Max(cyrillic, latin));
        if (max == 0) return null;
        if (max == hebrew && hebrew > latin) return "he";
        if (max == arabic && arabic > latin) return "ar";
        if (max == cyrillic && cyrillic > latin) return "ru";
        return null;
    }
}
