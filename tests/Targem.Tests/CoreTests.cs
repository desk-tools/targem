using System.Text;
using System.Windows.Input;
using Targem.Core;
using Targem.Interop;

namespace Targem.Tests;

public class TextChunkerTests
{
    [Fact]
    public void Short_text_is_one_chunk()
    {
        Assert.Equal(["hello world"], TextChunker.Split("hello world", 100, false));
    }

    [Fact]
    public void Long_text_splits_within_limit_and_round_trips()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 200; i++) sb.Append($"Sentence number {i} is here. ");
        sb.Append('\n');
        sb.Append(new string('x', 900)); // no spaces at all
        var text = sb.ToString();

        var chunks = TextChunker.Split(text, 300, false);
        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Length <= 300));
        Assert.Equal(text, string.Concat(chunks));
    }

    [Fact]
    public void Utf8_measure_respects_byte_limit()
    {
        var text = string.Concat(Enumerable.Repeat("שלום עולם, זה משפט בעברית. ", 60));
        var chunks = TextChunker.Split(text, 480, true);
        Assert.All(chunks, c => Assert.True(Encoding.UTF8.GetByteCount(c) <= 480));
        Assert.Equal(text, string.Concat(chunks));
    }

    [Fact]
    public void Prefers_line_boundaries()
    {
        var line = new string('a', 60) + "\n";
        var chunks = TextChunker.Split(line + line + line, 130, false);
        Assert.Equal(2, chunks.Count);
        Assert.EndsWith("\n", chunks[0]);
    }
}

public class LanguagesTests
{
    [Theory]
    [InlineData("שלום לכולם, מה שלומכם?", "he")]
    [InlineData("Hello everyone", null)]
    [InlineData("Привет всем", "ru")]
    [InlineData("مرحبا", "ar")]
    [InlineData("12345", null)]
    public void Guesses_by_script(string text, string? expected) =>
        Assert.Equal(expected, Languages.GuessByScript(text));

    [Theory]
    [InlineData("iw", "he")]
    [InlineData("EN-US", "en")]
    [InlineData("zh-CN", "zh")]
    public void Normalizes_codes(string input, string expected) =>
        Assert.Equal(expected, Languages.Normalize(input));
}

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+T")]
    [InlineData("Ctrl+Shift+F9")]
    [InlineData("Alt+Win+1")]
    [InlineData("F8")]
    public void Parses_and_formats(string text) =>
        Assert.Equal(text, Hotkey.Parse(text)!.ToString());

    [Theory]
    [InlineData("T")]
    [InlineData("Shift+T")]
    [InlineData("Ctrl+")]
    [InlineData("")]
    [InlineData("Ctrl+Bogus")]
    public void Rejects_invalid(string text) => Assert.Null(Hotkey.Parse(text));

    [Fact]
    public void Native_values()
    {
        var hk = new Hotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.T);
        Assert.Equal(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, hk.NativeModifiers);
        Assert.Equal((uint)'T', hk.VirtualKey);
    }
}

public class CacheTests
{
    [Fact]
    public void Evicts_least_recently_used()
    {
        var cache = new TranslationCache<int>(2);
        cache.Set("a", 1);
        cache.Set("b", 2);
        Assert.True(cache.TryGet("a", out _)); // a is now most recent
        cache.Set("c", 3);
        Assert.False(cache.TryGet("b", out _));
        Assert.True(cache.TryGet("a", out var a) && a == 1);
        Assert.True(cache.TryGet("c", out var c) && c == 3);
    }
}

public class SecretsTests
{
    [Fact]
    public void Round_trips_and_never_stores_plain_text()
    {
        var cfg = new EngineConfig { ApiKey = "abc-123:fx" };
        Assert.NotNull(cfg.ProtectedKey);
        Assert.DoesNotContain("abc-123", cfg.ProtectedKey);
        Assert.Equal("abc-123:fx", cfg.ApiKey);
        cfg.ApiKey = "  ";
        Assert.Null(cfg.ProtectedKey);
    }
}
