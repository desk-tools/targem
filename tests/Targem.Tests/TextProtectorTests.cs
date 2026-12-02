using Targem.Core;

namespace Targem.Tests;

public class TextProtectorTests
{
    [Theory]
    [InlineData("Open `npm run build` now", "`npm run build`")]
    [InlineData("See https://example.com/docs/page.html for details", "https://example.com/docs/page.html")]
    [InlineData("Edit C:\\Users\\User\\file.txt please", "C:\\Users\\User\\file.txt")]
    [InlineData("Look at src/app/main.ts first", "src/app/main.ts")]
    [InlineData("Call getUserName to fetch it", "getUserName")]
    [InlineData("Set MY_API_TOKEN in the env", "MY_API_TOKEN")]
    [InlineData("Run it with --dry-run enabled", "--dry-run")]
    [InlineData("The console.log output is empty", "console.log")]
    [InlineData("Use the TranslationService class", "TranslationService")]
    [InlineData("Press Ctrl+Alt+T to translate", "Ctrl+Alt+T")]
    [InlineData("Then call fetchData() again", "fetchData()")]
    [InlineData("Then call api.get(id) again", "api.get(id)")]
    [InlineData("Read $HOME first", "$HOME")]
    public void Protects_technical_tokens(string input, string token)
    {
        var p = TextProtector.Protect(input);
        Assert.Contains(token, p.Tokens);
        Assert.DoesNotContain(token, p.Text);
    }

    [Theory]
    [InlineData("This is a normal English sentence, e.g. a simple one.")]
    [InlineData("The state-of-the-art model works well and/or fast.")]
    [InlineData("Select the file(s) and the user(s) you need.")]
    public void Leaves_plain_prose_alone(string input)
    {
        var p = TextProtector.Protect(input);
        Assert.Empty(p.Tokens);
        Assert.Equal(input, p.Text);
    }

    [Fact]
    public void Restore_round_trips_and_tolerates_spacing()
    {
        var p = TextProtector.Protect("Run `dotnet build` in src/app/main.ts");
        Assert.Equal(2, p.Tokens.Count);
        var engineOutput = p.Text.Replace("[[0]]", "[[ 0 ]]");
        Assert.Equal("Run `dotnet build` in src/app/main.ts", p.Restore(engineOutput));
    }

    [Fact]
    public void Restore_adds_hyphen_after_attached_hebrew_prefix()
    {
        var p = TextProtector.Protect("Open settings.json now");
        var restored = p.Restore("פתח ב[[0]] עכשיו");
        Assert.Equal("פתח ב-settings.json עכשיו", restored);
    }

    [Fact]
    public void Uses_letter_tokens_when_text_already_has_double_brackets()
    {
        var p = TextProtector.Protect("See [[wiki]] and getUserName");
        Assert.Contains("XQ0QX", p.Text);
        Assert.Equal("See [[wiki]] and getUserName", p.Restore(p.Text));
    }

    [Fact]
    public void Only_placeholders_is_not_translatable()
    {
        Assert.False(TextProtector.Protect("src/app/main.ts").HasTranslatableContent);
        Assert.True(TextProtector.Protect("Open src/app/main.ts").HasTranslatableContent);
    }

    [Fact]
    public void Segments_fenced_code_and_round_trips()
    {
        var text = "Do this:\n```bash\nnpm install\nnpm test\n```\nThen continue.";
        var segs = TextProtector.Segment(text, detectCode: true);
        Assert.Equal(3, segs.Count);
        Assert.Equal(SegmentKind.Text, segs[0].Kind);
        Assert.Equal(SegmentKind.Code, segs[1].Kind);
        Assert.Contains("npm install", segs[1].Text);
        Assert.Equal(SegmentKind.Text, segs[2].Kind);
        Assert.Equal(text, string.Concat(segs.Select(s => s.Text)));
    }

    [Theory]
    [InlineData("$ npm run build", true)]
    [InlineData("PS C:\\Users\\User> dotnet build", true)]
    [InlineData("const x = foo(1);", true)]
    [InlineData("}", true)]
    [InlineData("// a comment", true)]
    [InlineData("This is a sentence.", false)]
    [InlineData("Costs $5 per month", false)]
    [InlineData("Paris (France);", false)]
    [InlineData("if (ready) {", true)]
    [InlineData("doWork(1, 2);", true)]
    public void Detects_code_lines(string line, bool expected) =>
        Assert.Equal(expected, TextProtector.IsCodeLine(line));

    [Fact]
    public void Without_detection_everything_is_text()
    {
        var segs = TextProtector.Segment("```\ncode\n```", detectCode: false);
        Assert.Single(segs);
        Assert.Equal(SegmentKind.Text, segs[0].Kind);
    }
}
