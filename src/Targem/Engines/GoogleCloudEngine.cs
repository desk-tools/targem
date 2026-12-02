using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Targem.Core;

namespace Targem.Engines;

/// <summary>Google Cloud Translation API (Basic, v2) with an API key.</summary>
public sealed class GoogleCloudEngine : TranslationEngine
{
    public override EngineInfo Info { get; } = new(
        Id: "google-cloud",
        Name: "Google Cloud Translation",
        Description: "ה-API הרשמי של Google, עם 500,000 תווים בחינם בכל חודש. "
                   + "צריך פרויקט ב-Google Cloud עם חשבון חיוב, להפעיל את Cloud Translation API וליצור API key.",
        Badge: "500,000 תווים בחודש · דורש מפתח",
        RequiresKey: true,
        Fields: [EngineField.ApiKey],
        SignupUrl: "https://console.cloud.google.com/apis/library/translate.googleapis.com",
        FreeTier: "500,000 תווים בחודש",
        MaxChunk: 5000);

    public override async Task<EngineResult> TranslateAsync(
        IReadOnlyList<string> texts, string? source, string target, EngineConfig cfg, CancellationToken ct)
    {
        var key = Required(cfg.ApiKey, "API key ל-Google Cloud");
        var results = new string[texts.Count];
        string? detected = null;

        foreach (var batch in Batch(texts, maxItems: 100, maxChars: 28000))
        {
            var payload = new Dictionary<string, object>
            {
                ["q"] = batch.Select(b => b.Text).ToArray(),
                ["target"] = Map(target),
                ["format"] = "text",
            };
            if (source is not null) payload["source"] = Map(source);

            using var request = new HttpRequestMessage(HttpMethod.Post, "https://translation.googleapis.com/language/translate/v2")
            {
                Content = JsonContent.Create(payload),
            };
            // Header instead of ?key= so the key never appears in a URL.
            request.Headers.Add("X-goog-api-key", key);

            using var doc = await SendAsync(request, ct).ConfigureAwait(false);
            var items = doc.RootElement.GetProperty("data").GetProperty("translations");
            if (items.GetArrayLength() != batch.Count)
                throw new EngineException("התקבלה תגובה לא צפויה מ-Google Cloud.");

            for (int j = 0; j < batch.Count; j++)
            {
                var item = items[j];
                // format=text returns plain text - decoding would corrupt literal "&lt;" in the source.
                results[batch[j].Index] = item.GetProperty("translatedText").GetString() ?? "";
                if (detected is null && item.TryGetProperty("detectedSourceLanguage", out var dl))
                    detected = Languages.Normalize(dl.GetString());
            }
        }
        return new EngineResult(results, detected);
    }

    private static string Map(string code) => code == "zh" ? "zh-CN" : code;
}
