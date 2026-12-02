using System.Text;
using System.Text.RegularExpressions;
using Targem.Engines;

namespace Targem.Core;

public sealed record TranslationRequest(string Text, string? EngineId = null, string? TargetOverride = null);

public sealed record TranslationOutcome(
    IReadOnlyList<TextSegment> Segments,
    string PlainText,
    string EngineId,
    string EngineName,
    string? DetectedSource,
    string Target,
    string? Notice);

/// <summary>A failure with a user-facing Hebrew message.</summary>
public sealed class TranslationException(string message) : Exception(message);

/// <summary>
/// Orchestrates a translation: technical-term protection, chunking, engine choice,
/// automatic fallback, reverse direction (text already in the target language) and caching.
/// </summary>
public sealed class TranslationService(Func<AppSettings> settings)
{
    public const int MaxInputLength = 30000;

    private static readonly Regex EdgeWhitespace = new(@"^(\s*)(.*?)(\s*)$", RegexOptions.Singleline | RegexOptions.Compiled);
    private readonly TranslationCache<TranslationOutcome> _cache = new(300);

    public void ClearCache() => _cache.Clear();

    public async Task<TranslationOutcome> TranslateAsync(TranslationRequest request, CancellationToken ct)
    {
        var s = settings();
        var text = (request.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n', ' ', '\t');
        if (text.Length == 0)
            throw new TranslationException("לא נמצא טקסט לתרגום.");
        if (text.Length > MaxInputLength)
            throw new TranslationException($"הטקסט ארוך מדי ({text.Length:N0} תווים). המקסימום הוא {MaxInputLength:N0} תווים.");

        string? source = s.SourceLanguage == Languages.Auto ? null : s.SourceLanguage;
        string target = request.TargetOverride ?? s.TargetLanguage;
        bool mayReverse = s.ReverseWhenSameLanguage && request.TargetOverride is null && s.ReverseLanguage != target;
        if (mayReverse && (source ?? Languages.GuessByScript(text)) == target)
        {
            target = s.ReverseLanguage;
            mayReverse = false;
        }

        var chain = BuildChain(s, request.EngineId);
        if (chain.Count == 0)
        {
            var primary = EngineRegistry.Find(request.EngineId ?? s.PrimaryEngine) ?? EngineRegistry.All[0];
            throw new TranslationException($"המנוע \"{primary.Info.Name}\" עדיין לא הוגדר. אפשר להגדיר מפתח בהגדרות ← מנועי תרגום, או לבחור מנוע אחר.");
        }

        var failures = new List<string>();
        foreach (var engine in chain)
        {
            try
            {
                var outcome = await RunAsync(engine, text, source, target, s, ct).ConfigureAwait(false);
                if (mayReverse && outcome.DetectedSource == target)
                    outcome = await RunAsync(engine, text, source, s.ReverseLanguage, s, ct).ConfigureAwait(false);

                return failures.Count == 0
                    ? outcome
                    : outcome with { Notice = string.Join(" ", failures) + $" תורגם בעזרת {engine.Info.Name}." };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (EngineException ex)
            {
                failures.Add($"{engine.Info.Name}: {ex.Message}");
                Log.Error($"Engine {engine.Info.Id} failed", ex);
            }
            catch (Exception ex)
            {
                failures.Add($"{engine.Info.Name}: שגיאה לא צפויה.");
                Log.Error($"Engine {engine.Info.Id} crashed", ex);
            }
        }

        throw new TranslationException(failures.Count == 1
            ? failures[0]
            : "כל המנועים נכשלו:\n" + string.Join("\n", failures.Select(f => "• " + f)));
    }

    /// <summary>Engines to try, in order. An explicit engine choice disables fallback.</summary>
    internal static List<TranslationEngine> BuildChain(AppSettings s, string? explicitEngine)
    {
        var chain = new List<TranslationEngine>();
        if (explicitEngine is not null)
        {
            var e = EngineRegistry.Find(explicitEngine);
            if (e is not null && e.IsConfigured(s.Engine(e.Info.Id))) chain.Add(e);
            return chain;
        }

        var primary = EngineRegistry.Find(s.PrimaryEngine);
        if (primary is not null && primary.IsConfigured(s.Engine(primary.Info.Id))) chain.Add(primary);
        if (s.UseFallback)
        {
            chain.AddRange(EngineRegistry.All.Where(e =>
                e != primary && s.Engine(e.Info.Id).Enabled && e.IsConfigured(s.Engine(e.Info.Id))));
        }
        return chain;
    }

    private async Task<TranslationOutcome> RunAsync(
        TranslationEngine engine, string text, string? source, string target, AppSettings s, CancellationToken ct)
    {
        var cacheKey = $"{engine.Info.Id}\u001f{source}\u001f{target}\u001f{s.ProtectTechnicalTerms}\u001f{text}";
        if (_cache.TryGet(cacheKey, out var cached)) return cached;

        var segments = TextProtector.Segment(text, s.ProtectTechnicalTerms);

        // Collect every chunk that needs translation into one flat list (lets engines batch).
        var pieces = new List<string>();
        var plans = new List<SegmentPlan>();
        foreach (var seg in segments)
        {
            if (seg.Kind == SegmentKind.Code)
            {
                plans.Add(new SegmentPlan(seg, null, []));
                continue;
            }

            var edge = EdgeWhitespace.Match(seg.Text);
            var core = edge.Groups[2].Value;
            var prot = s.ProtectTechnicalTerms ? TextProtector.Protect(core) : TextProtector.NoProtection(core);
            if (core.Length == 0 || !prot.HasTranslatableContent)
            {
                plans.Add(new SegmentPlan(seg, null, []));
                continue;
            }

            var chunkPlans = new List<ChunkPlan>();
            foreach (var chunk in TextChunker.Split(prot.Text, engine.Info.MaxChunk, engine.Info.ChunkInUtf8Bytes))
            {
                var m = EdgeWhitespace.Match(chunk);
                var chunkCore = m.Groups[2].Value;
                int index = -1;
                if (chunkCore.Length > 0)
                {
                    index = pieces.Count;
                    pieces.Add(chunkCore);
                }
                chunkPlans.Add(new ChunkPlan(m.Groups[1].Value, index, chunkCore, m.Groups[3].Value));
            }
            plans.Add(new SegmentPlan(seg, prot, chunkPlans, edge.Groups[1].Value, edge.Groups[3].Value));
        }

        string? detected = null;
        IReadOnlyList<string> translated = [];
        if (pieces.Count > 0)
        {
            var result = await engine.TranslateAsync(pieces, source, target, s.Engine(engine.Info.Id), ct).ConfigureAwait(false);
            if (result.Translations.Count != pieces.Count)
                throw new EngineException("מספר התרגומים שהתקבלו לא תואם לבקשה.");
            translated = result.Translations;
            detected = result.DetectedLanguage;
        }

        var output = new List<TextSegment>();
        foreach (var plan in plans)
        {
            if (plan.Protected is null)
            {
                output.Add(plan.Original);
                continue;
            }
            var sb = new StringBuilder();
            foreach (var c in plan.Chunks)
                sb.Append(c.Lead).Append(c.Index >= 0 ? translated[c.Index].Trim() : c.Core).Append(c.Trail);
            var restored = plan.Protected.Restore(sb.ToString());
            output.Add(new TextSegment(SegmentKind.Text, plan.Lead + restored + plan.Trail));
        }

        var merged = Merge(output);
        var outcome = new TranslationOutcome(
            merged,
            string.Concat(merged.Select(x => x.Text)).Trim('\n'),
            engine.Info.Id,
            engine.Info.Name,
            detected ?? (source is null ? Languages.GuessByScript(text) : source),
            target,
            null);
        _cache.Set(cacheKey, outcome);
        return outcome;
    }

    private static List<TextSegment> Merge(List<TextSegment> segments)
    {
        var merged = new List<TextSegment>();
        foreach (var seg in segments)
        {
            if (merged.Count > 0 && merged[^1].Kind == seg.Kind)
                merged[^1] = merged[^1] with { Text = merged[^1].Text + seg.Text };
            else
                merged.Add(seg);
        }
        return merged;
    }

    private sealed record ChunkPlan(string Lead, int Index, string Core, string Trail);

    private sealed record SegmentPlan(
        TextSegment Original, ProtectedText? Protected, List<ChunkPlan> Chunks, string Lead = "", string Trail = "");
}
