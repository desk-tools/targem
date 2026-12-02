using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Targem.Core;

namespace Targem.Engines;

/// <summary>DeepL API (Free keys end with ":fx" and use api-free.deepl.com).</summary>
public sealed class DeepLEngine : TranslationEngine
{
    public override EngineInfo Info { get; } = new(
        Id: "deepl",
        Name: "DeepL",
        Description: "איכות תרגום גבוהה מאוד. המסלול DeepL API Free כולל 500,000 תווים בחודש. מפתח חינמי מסתיים ב-:fx. "
                   + "בהרשמה מבקשים כרטיס אשראי לאימות.",
        Badge: "500,000 תווים בחודש · דורש מפתח",
        RequiresKey: true,
        Fields: [EngineField.ApiKey],
        SignupUrl: "https://www.deepl.com/pro-api",
        FreeTier: "500,000 תווים בחודש (API Free)",
        MaxChunk: 30000);

    public override async Task<EngineResult> TranslateAsync(
        IReadOnlyList<string> texts, string? source, string target, EngineConfig cfg, CancellationToken ct)
    {
        var key = Required(cfg.ApiKey, "מפתח API ל-DeepL");
        var host = key.EndsWith(":fx", StringComparison.OrdinalIgnoreCase) ? "https://api-free.deepl.com" : "https://api.deepl.com";
        var results = new string[texts.Count];
        string? detected = null;

        foreach (var batch in Batch(texts, maxItems: 50, maxChars: 100_000))
        {
            var payload = new Dictionary<string, object>
            {
                ["text"] = batch.Select(b => b.Text).ToArray(),
                ["target_lang"] = MapTarget(target),
            };
            if (source is not null) payload["source_lang"] = source.ToUpperInvariant();

            using var request = new HttpRequestMessage(HttpMethod.Post, $"{host}/v2/translate")
            {
                Content = JsonContent.Create(payload),
            };
            request.Headers.TryAddWithoutValidation("Authorization", $"DeepL-Auth-Key {key}");

            using var doc = await SendAsync(request, ct).ConfigureAwait(false);
            var items = doc.RootElement.GetProperty("translations");
            if (items.GetArrayLength() != batch.Count)
                throw new EngineException("התקבלה תגובה לא צפויה מ-DeepL.");

            for (int j = 0; j < batch.Count; j++)
            {
                var item = items[j];
                results[batch[j].Index] = item.GetProperty("text").GetString() ?? "";
                if (detected is null && item.TryGetProperty("detected_source_language", out var dl))
                    detected = Languages.Normalize(dl.GetString());
            }
        }
        return new EngineResult(results, detected);
    }

    private static string MapTarget(string code) => code switch
    {
        "en" => "EN-US",
        "pt" => "PT-BR",
        "zh" => "ZH-HANS",
        _ => code.ToUpperInvariant(),
    };
}
