using System.Net;
using System.Net.Http;
using System.Text.Json;
using Targem.Core;

namespace Targem.Engines;

public enum EngineField { ApiKey, Region, Endpoint, Email }

public sealed record EngineInfo(
    string Id,
    string Name,
    string Description,
    string Badge,
    bool RequiresKey,
    IReadOnlyList<EngineField> Fields,
    string? SignupUrl,
    string FreeTier,
    int MaxChunk,
    bool ChunkInUtf8Bytes = false);

public sealed record EngineResult(IReadOnlyList<string> Translations, string? DetectedLanguage);

/// <summary>A failure with a user-facing Hebrew message.</summary>
public sealed class EngineException(string message, Exception? inner = null) : Exception(message, inner);

public abstract class TranslationEngine
{
    public abstract EngineInfo Info { get; }

    public virtual bool IsConfigured(EngineConfig cfg) =>
        !Info.RequiresKey || !string.IsNullOrWhiteSpace(cfg.ApiKey);

    /// <summary>Translates each text; returns one translation per input, in order.</summary>
    /// <param name="source">ISO code, or null for auto-detect.</param>
    public abstract Task<EngineResult> TranslateAsync(
        IReadOnlyList<string> texts, string? source, string target, EngineConfig cfg, CancellationToken ct);

    protected static HttpClient Http => EngineHttp.Client;

    protected static async Task<JsonDocument> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            throw new EngineException("השירות לא הגיב בזמן. נסה שוב.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new EngineException($"אין חיבור לשירות התרגום ({request.RequestUri?.Host}).", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new EngineException(DescribeHttpError(response.StatusCode, body));

            try
            {
                return JsonDocument.Parse(body);
            }
            catch (JsonException ex)
            {
                if (LooksLikeFilterBlock(body))
                    throw new EngineException("החיבור לשירות נחסם על ידי מסנן הרשת (NetFree).", ex);
                throw new EngineException("התקבלה תגובה לא צפויה מהשירות.", ex);
            }
        }
    }

    private static string DescribeHttpError(HttpStatusCode status, string body)
    {
        if (LooksLikeFilterBlock(body) || (int)status == 418)
            return "החיבור לשירות נחסם על ידי מסנן הרשת (NetFree).";

        var baseMessage = (int)status switch
        {
            400 => "השירות דחה את הבקשה",
            401 or 403 => "המפתח שגוי, פג תוקף, או שאין לו הרשאה לשירות הזה",
            404 => "כתובת השירות שגויה",
            413 or 414 => "הטקסט ארוך מדי עבור השירות הזה",
            429 => "יותר מדי בקשות או שהמכסה נוצלה. נסה שוב מאוחר יותר",
            456 => "המכסה של המנוע נוצלה",
            >= 500 => "שגיאת שרת אצל ספק התרגום",
            _ => "השירות החזיר שגיאה",
        };
        var detail = ExtractServerMessage(body);
        return detail is null
            ? $"{baseMessage} ({(int)status})."
            : $"{baseMessage} ({(int)status}): {detail}";
    }

    private static bool LooksLikeFilterBlock(string body) =>
        body.Contains("netfree", StringComparison.OrdinalIgnoreCase);

    internal static string? ExtractServerMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            string? msg = null;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("error", out var err))
                {
                    msg = err.ValueKind switch
                    {
                        JsonValueKind.String => err.GetString(),
                        JsonValueKind.Object when err.TryGetProperty("message", out var m) => m.GetString(),
                        _ => null,
                    };
                }
                if (msg is null && root.TryGetProperty("message", out var m2) && m2.ValueKind == JsonValueKind.String)
                    msg = m2.GetString();
                if (msg is null && root.TryGetProperty("responseDetails", out var d) && d.ValueKind == JsonValueKind.String)
                    msg = d.GetString();
            }
            return Truncate(msg);
        }
        catch (JsonException)
        {
            return null; // HTML error pages are not useful to show
        }
    }

    protected static string? Truncate(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : (s.Length > 200 ? s[..200] + "…" : s.Trim());

    protected static string Required(string? value, string fieldName) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new EngineException($"לא הוגדר {fieldName}. אפשר להגדיר אותו בהגדרות ← מנועי תרגום.")
            : value.Trim();

    /// <summary>Groups texts into batches limited by item count and total length.</summary>
    protected static IEnumerable<List<(int Index, string Text)>> Batch(IReadOnlyList<string> texts, int maxItems, int maxChars)
    {
        var batch = new List<(int, string)>();
        int chars = 0;
        for (int i = 0; i < texts.Count; i++)
        {
            if (batch.Count > 0 && (batch.Count >= maxItems || chars + texts[i].Length > maxChars))
            {
                yield return batch;
                batch = new List<(int, string)>();
                chars = 0;
            }
            batch.Add((i, texts[i]));
            chars += texts[i].Length;
        }
        if (batch.Count > 0) yield return batch;
    }
}

internal static class EngineHttp
{
    public static readonly HttpClient Client = Create();

    private static HttpClient Create()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Targem/1.0");
        return client;
    }
}
