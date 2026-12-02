using System.Net;
using System.Net.Http;
using System.Text.Json;
using Targem.Core;

namespace Targem.Engines;

/// <summary>MyMemory (translated.net). Free, no key; an email raises the daily quota.</summary>
public sealed class MyMemoryEngine : TranslationEngine
{
    public override EngineInfo Info { get; } = new(
        Id: "mymemory",
        Name: "MyMemory",
        Description: "שירות תרגום חינמי בלי מפתח. מכסה של כ-5,000 תווים ביום, ועם כתובת אימייל כ-50,000. "
                   + "האיכות משתנה, ולכן הוא מתאים בעיקר כמנוע גיבוי.",
        Badge: "חינמי · ללא מפתח",
        RequiresKey: false,
        Fields: [EngineField.Email],
        SignupUrl: "https://mymemory.translated.net/doc/usagelimits.php",
        FreeTier: "5,000 תווים ביום (50,000 עם אימייל)",
        MaxChunk: 480,
        ChunkInUtf8Bytes: true);

    public override async Task<EngineResult> TranslateAsync(
        IReadOnlyList<string> texts, string? source, string target, EngineConfig cfg, CancellationToken ct)
    {
        var results = new string[texts.Count];
        string? detected = null;
        var pair = $"{(source is null ? "autodetect" : Map(source))}|{Map(target)}";

        for (int i = 0; i < texts.Count; i++)
        {
            var url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(texts[i])
                    + "&langpair=" + Uri.EscapeDataString(pair);
            if (!string.IsNullOrWhiteSpace(cfg.Email))
                url += "&de=" + Uri.EscapeDataString(cfg.Email.Trim());

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var doc = await SendAsync(request, ct).ConfigureAwait(false);
            var root = doc.RootElement;

            if (root.TryGetProperty("quotaFinished", out var q) && q.ValueKind == JsonValueKind.True)
                throw new EngineException("המכסה היומית של MyMemory נוצלה.");

            int status = 200;
            if (root.TryGetProperty("responseStatus", out var st))
            {
                if (st.ValueKind == JsonValueKind.Number) status = st.GetInt32();
                else if (st.ValueKind == JsonValueKind.String && int.TryParse(st.GetString(), out var s)) status = s;
            }
            if (status != 200)
            {
                var details = root.TryGetProperty("responseDetails", out var d) ? d.GetString() : null;
                throw new EngineException($"MyMemory החזיר שגיאה ({status}): {Truncate(details) ?? "ללא פירוט"}");
            }

            var data = root.GetProperty("responseData");
            var text = data.TryGetProperty("translatedText", out var t) ? t.GetString() : null;
            if (text is null)
                throw new EngineException("MyMemory לא החזיר תרגום לטקסט הזה.");
            results[i] = WebUtility.HtmlDecode(text);

            if (detected is null && data.TryGetProperty("detectedLanguage", out var dl) && dl.ValueKind == JsonValueKind.String)
                detected = Languages.Normalize(dl.GetString());
        }
        return new EngineResult(results, detected);
    }

    private static string Map(string code) => code == "zh" ? "zh-CN" : code;
}
