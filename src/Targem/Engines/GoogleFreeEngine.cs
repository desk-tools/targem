using System.Net.Http;
using System.Text;
using System.Text.Json;
using Targem.Core;

namespace Targem.Engines;

/// <summary>Google's public web-translate endpoint (client=gtx). No key, unofficial.</summary>
public sealed class GoogleFreeEngine : TranslationEngine
{
    public override EngineInfo Info { get; } = new(
        Id: "google-free",
        Name: "Google Translate (חינמי)",
        Description: "ממשק התרגום הציבורי של Google. עובד מיד, בלי הרשמה ובלי מפתח, ואיכותו טובה בעברית. "
                   + "זה ממשק לא רשמי, ו-Google יכולה להגביל או לשנות אותו בלי הודעה. לכן כדאי להגדיר גם מנוע גיבוי.",
        Badge: "חינמי · ללא מפתח",
        RequiresKey: false,
        Fields: [],
        SignupUrl: null,
        FreeTier: "ללא מכסה מוצהרת",
        MaxChunk: 4500);

    public override async Task<EngineResult> TranslateAsync(
        IReadOnlyList<string> texts, string? source, string target, EngineConfig cfg, CancellationToken ct)
    {
        var results = new string[texts.Count];
        string? detected = null;
        var sl = source is null ? "auto" : Map(source);
        var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={sl}&tl={Map(target)}&dt=t&ie=UTF-8&oe=UTF-8";

        for (int i = 0; i < texts.Count; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new FormUrlEncodedContent([new("q", texts[i])]),
            };
            using var doc = await SendAsync(request, ct).ConfigureAwait(false);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
                throw new EngineException("התקבלה תגובה לא צפויה מ-Google.");

            var sb = new StringBuilder();
            if (root[0].ValueKind == JsonValueKind.Array)
            {
                foreach (var seg in root[0].EnumerateArray())
                {
                    if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                        sb.Append(seg[0].GetString());
                }
            }
            results[i] = sb.ToString();

            if (detected is null && root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
                detected = Languages.Normalize(root[2].GetString());
        }
        return new EngineResult(results, detected);
    }

    private static string Map(string code) => code == "zh" ? "zh-CN" : code;
}
