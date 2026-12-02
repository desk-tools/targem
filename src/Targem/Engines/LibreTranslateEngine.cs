using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Targem.Core;

namespace Targem.Engines;

/// <summary>LibreTranslate - open source; self-hosted (no key) or a public server with a key.</summary>
public sealed class LibreTranslateEngine : TranslationEngine
{
    private const string DefaultEndpoint = "https://libretranslate.com";

    public override EngineInfo Info { get; } = new(
        Id: "libretranslate",
        Name: "LibreTranslate",
        Description: "מנוע קוד פתוח. אפשר להריץ שרת משלך (אז לא צריך מפתח) או להשתמש בשרת הציבורי libretranslate.com עם מפתח. "
                   + "האיכות בעברית בינונית.",
        Badge: "קוד פתוח · דורש שרת או מפתח",
        RequiresKey: false,
        Fields: [EngineField.Endpoint, EngineField.ApiKey],
        SignupUrl: "https://portal.libretranslate.com",
        FreeTier: "תלוי בשרת",
        MaxChunk: 5000);

    /// <summary>Usable with a custom server, or with a key for the public server.</summary>
    public override bool IsConfigured(EngineConfig cfg) =>
        !string.IsNullOrWhiteSpace(cfg.Endpoint) || !string.IsNullOrWhiteSpace(cfg.ApiKey);

    public override async Task<EngineResult> TranslateAsync(
        IReadOnlyList<string> texts, string? source, string target, EngineConfig cfg, CancellationToken ct)
    {
        if (!IsConfigured(cfg))
            throw new EngineException("לא הוגדרו כתובת שרת או מפתח ל-LibreTranslate. אפשר להגדיר אותם בהגדרות ← מנועי תרגום.");

        var endpoint = string.IsNullOrWhiteSpace(cfg.Endpoint) ? DefaultEndpoint : cfg.Endpoint.Trim().TrimEnd('/');
        var key = cfg.ApiKey;
        var results = new string[texts.Count];
        string? detected = null;

        for (int i = 0; i < texts.Count; i++)
        {
            var payload = new Dictionary<string, object>
            {
                ["q"] = texts[i],
                ["source"] = source ?? "auto",
                ["target"] = target,
                ["format"] = "text",
            };
            if (!string.IsNullOrWhiteSpace(key)) payload["api_key"] = key;

            using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/translate")
            {
                Content = JsonContent.Create(payload),
            };
            using var doc = await SendAsync(request, ct).ConfigureAwait(false);
            var root = doc.RootElement;
            results[i] = root.GetProperty("translatedText").GetString() ?? "";
            if (detected is null && root.TryGetProperty("detectedLanguage", out var dl) && dl.ValueKind == JsonValueKind.Object
                && dl.TryGetProperty("language", out var lang))
                detected = Languages.Normalize(lang.GetString());
        }
        return new EngineResult(results, detected);
    }
}
