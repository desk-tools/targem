using Targem.Core;
using Targem.Engines;

namespace Targem.Tests;

/// <summary>
/// Calls the real no-key engines over the network. Runs only when TARGEM_LIVE=1,
/// so the normal test run stays offline and deterministic.
/// </summary>
public class LiveEngineTests
{
    private static bool Enabled => Environment.GetEnvironmentVariable("TARGEM_LIVE") == "1";

    [Theory]
    [InlineData("google-free")]
    [InlineData("mymemory")]
    public async Task No_key_engines_translate_to_hebrew(string engineId)
    {
        if (!Enabled) return;
        var engine = EngineRegistry.Find(engineId)!;
        var result = await engine.TranslateAsync(["Hello world. The build finished successfully."], null, "he", new EngineConfig(), CancellationToken.None);
        Assert.Single(result.Translations);
        Assert.Contains(result.Translations[0], ch => ch >= 'א' && ch <= 'ת');
    }

    [Fact]
    public async Task Service_keeps_code_and_terms_intact()
    {
        if (!Enabled) return;
        var settings = new AppSettings();
        var service = new TranslationService(() => settings);
        var input = "Run the tests, then open src/app/main.ts and call getUserName().\n```\nnpm test\n```\nIt should pass.";
        var outcome = await service.TranslateAsync(new TranslationRequest(input), CancellationToken.None);

        Assert.Equal("google-free", outcome.EngineId);
        Assert.Contains("src/app/main.ts", outcome.PlainText);
        Assert.Contains("getUserName()", outcome.PlainText);
        Assert.Contains(outcome.Segments, s => s.Kind == SegmentKind.Code && s.Text.Contains("npm test"));
        Assert.Equal("en", outcome.DetectedSource);
    }

    [Fact]
    public async Task Hebrew_input_is_reversed_to_english()
    {
        if (!Enabled) return;
        var settings = new AppSettings();
        var service = new TranslationService(() => settings);
        var outcome = await service.TranslateAsync(new TranslationRequest("שלום, מה שלומך היום?"), CancellationToken.None);
        Assert.Equal("en", outcome.Target);
        Assert.Contains(outcome.PlainText, char.IsAsciiLetter);
    }
}
