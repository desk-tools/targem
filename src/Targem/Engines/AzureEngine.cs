using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Targem.Core;

namespace Targem.Engines;

/// <summary>Microsoft Translator (Azure AI Translator), REST v3.</summary>
public sealed class AzureEngine : TranslationEngine
{
    private const string DefaultEndpoint = "https://api.cognitive.microsofttranslator.com";

    public override EngineInfo Info { get; } = new(
        Id: "azure",
        Name: "Microsoft Translator (Azure)",
        Description: "שירות התרגום הרשמי של מיקרוסופט, באיכות גבוהה בעברית. המסלול החינמי F0 כולל 2 מיליון תווים בחודש. "
                   + "כשהמכסה נגמרת השירות פשוט נעצר, ואין חיוב. בהקמה צריך ליצור משאב Translator בפורטל Azure, "
                   + "להעתיק את Key 1 ואת ה-Location (למשל westeurope).",
        Badge: "2 מיליון תווים בחודש · דורש מפתח",
        RequiresKey: true,
        Fields: [EngineField.ApiKey, EngineField.Region],
        SignupUrl: "https://portal.azure.com/#create/Microsoft.CognitiveServicesTextTranslation",
        FreeTier: "2,000,000 תווים בחודש (F0)",
        MaxChunk: 10000);

    public override async Task<EngineResult> TranslateAsync(
        IReadOnlyList<string> texts, string? source, string target, EngineConfig cfg, CancellationToken ct)
    {
        var key = Required(cfg.ApiKey, "מפתח API ל-Azure");
        var endpoint = string.IsNullOrWhiteSpace(cfg.Endpoint) ? DefaultEndpoint : cfg.Endpoint.Trim().TrimEnd('/');
        var url = $"{endpoint}/translate?api-version=3.0&to={Map(target)}";
        if (source is not null) url += $"&from={Map(source)}";

        var results = new string[texts.Count];
        string? detected = null;

        foreach (var batch in Batch(texts, maxItems: 100, maxChars: 45000))
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                // Dictionary keys are not camel-cased by JsonContent's web defaults; Azure expects "Text".
                Content = JsonContent.Create(batch.Select(b => new Dictionary<string, string> { ["Text"] = b.Text }).ToArray()),
            };
            request.Headers.Add("Ocp-Apim-Subscription-Key", key);
            if (!string.IsNullOrWhiteSpace(cfg.Region))
                request.Headers.Add("Ocp-Apim-Subscription-Region", cfg.Region.Trim());

            using var doc = await SendAsync(request, ct).ConfigureAwait(false);
            var items = doc.RootElement;
            if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() != batch.Count)
                throw new EngineException("התקבלה תגובה לא צפויה מ-Azure.");

            for (int j = 0; j < batch.Count; j++)
            {
                var item = items[j];
                results[batch[j].Index] = item.GetProperty("translations")[0].GetProperty("text").GetString() ?? "";
                if (detected is null && item.TryGetProperty("detectedLanguage", out var dl))
                    detected = Languages.Normalize(dl.GetProperty("language").GetString());
            }
        }
        return new EngineResult(results, detected);
    }

    private static string Map(string code) => code == "zh" ? "zh-Hans" : code;
}
