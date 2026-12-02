using System.Text;
using System.Text.RegularExpressions;

namespace Targem.Core;

public enum SegmentKind { Text, Code }

public sealed record TextSegment(SegmentKind Kind, string Text);

/// <summary>Text with technical tokens replaced by placeholders that engines leave untouched.</summary>
public sealed class ProtectedText
{
    private static readonly Regex BracketToken = new(@"\[\[\s*(\d+)\s*\]\]", RegexOptions.Compiled);
    private static readonly Regex LetterToken = new(@"XQ\s*(\d+)\s*QX", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal ProtectedText(string text, IReadOnlyList<string> tokens, bool useLetterTokens)
    {
        Text = text;
        Tokens = tokens;
        UseLetterTokens = useLetterTokens;
    }

    public string Text { get; }
    public IReadOnlyList<string> Tokens { get; }
    internal bool UseLetterTokens { get; }

    /// <summary>True when there is something left to translate besides placeholders and punctuation.</summary>
    public bool HasTranslatableContent
    {
        get
        {
            var stripped = (UseLetterTokens ? LetterToken : BracketToken).Replace(Text, " ");
            return stripped.Any(char.IsLetter);
        }
    }

    public string Restore(string translated)
    {
        if (Tokens.Count == 0) return translated;
        var regex = UseLetterTokens ? LetterToken : BracketToken;
        return regex.Replace(translated, m =>
        {
            if (!int.TryParse(m.Groups[1].Value, out var i) || i < 0 || i >= Tokens.Count) return m.Value;
            var token = Tokens[i];
            // Hebrew convention: a prefix letter attached to a Latin term gets a maqaf-hyphen (ב-settings.json).
            if (m.Index > 0 && IsHebrewLetter(translated[m.Index - 1]) && token.Length > 0 && token[0] < 128)
                return "-" + token;
            return token;
        });
    }

    private static bool IsHebrewLetter(char c) => c >= 'א' && c <= 'ת';
}

/// <summary>
/// Keeps code and technical terms out of machine translation:
/// fenced code blocks and code-looking lines become <see cref="SegmentKind.Code"/> segments,
/// and inline terms (paths, URLs, identifiers, flags...) are swapped for placeholders.
/// </summary>
public static class TextProtector
{
    private static readonly Regex Inline = new(
        """
        (?<code>`[^`\n]+`)
        |(?<url>\b(?:https?|ftp)://[^\s<>"'`]+[^\s<>"'`.,;:!?)\]])
        |(?<email>\b[\w.+-]+@[\w-]+(?:\.[\w-]+)+\b)
        |(?<winpath>\b[A-Za-z]:\\[^\s"'<>|`]*)
        |(?<path>(?<![\w/])(?:~|\.{1,2})?/[\w.@-]+(?:/[\w.@-]+)+/?|\b[\w.-]+(?:/[\w.@-]+)+\.\w{1,6}\b)
        |(?<shortcut>\b(?:Ctrl|Alt|Shift|Win|Cmd|Option)(?:\s?\+\s?\w+)+)
        |(?<flag>(?<![\w-])--[A-Za-z][\w-]*(?:=[^\s]+)?|(?<![\w-])-[A-Za-z]{1,2}\b)
        |(?<env>\$env:\w+|\$\{[A-Za-z_]\w*\}|\$[A-Za-z_]\w*|%[A-Za-z_]\w*%)
        |(?<call>\b[A-Za-z_][\w.]*\(\)|\b[A-Za-z_]\w*(?:[._]\w+|[a-z0-9][A-Z]\w*)\([^()\s]*\))
        |(?<member>\b[A-Za-z_]\w+(?:\.[A-Za-z_]\w+)+\b)
        |(?<snake>\b[A-Za-z][A-Za-z0-9]*_[A-Za-z0-9_]+\b)
        |(?<camel>\b[a-z]+[A-Z][A-Za-z0-9]*\b)
        |(?<pascal>\b[A-Z][a-z0-9]+(?:[A-Z][a-z0-9]*)+\b)
        """,
        RegexOptions.Compiled | RegexOptions.IgnorePatternWhitespace);

    private static readonly Regex PromptLine = new(@"^(\$|>>>|PS [A-Za-z]:\\[^>]*>|[A-Za-z]:\\[^>\s]*>)\s", RegexOptions.Compiled);
    private static readonly Regex BracesOnly = new(@"^[{}\[\]();,]+$", RegexOptions.Compiled);
    private static readonly Regex CodeChars = new(@"[=(){}<>]", RegexOptions.Compiled);
    private static readonly Regex CodeStatement = new(@"[={}]|\w\([^)]*\)\s*;$", RegexOptions.Compiled);

    /// <summary>Splits text into Text and Code segments. Concatenating all segments returns the input.</summary>
    public static List<TextSegment> Segment(string text, bool detectCode)
    {
        var result = new List<TextSegment>();
        if (string.IsNullOrEmpty(text)) return result;
        if (!detectCode)
        {
            result.Add(new TextSegment(SegmentKind.Text, text));
            return result;
        }

        var current = new StringBuilder();
        SegmentKind? currentKind = null;
        bool inFence = false;

        foreach (var line in SplitLinesKeepEndings(text))
        {
            var trimmed = line.Trim();
            SegmentKind kind;
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                kind = SegmentKind.Code;
                inFence = !inFence;
            }
            else if (inFence || IsCodeLine(trimmed))
            {
                kind = SegmentKind.Code;
            }
            else if (trimmed.Length == 0 && currentKind == SegmentKind.Code)
            {
                // A blank line closes a code run outside of fences.
                kind = SegmentKind.Text;
            }
            else
            {
                kind = SegmentKind.Text;
            }

            if (currentKind is not null && currentKind != kind)
            {
                result.Add(new TextSegment(currentKind.Value, current.ToString()));
                current.Clear();
            }
            currentKind = kind;
            current.Append(line);
        }

        if (currentKind is not null && current.Length > 0)
            result.Add(new TextSegment(currentKind.Value, current.ToString()));
        return result;
    }

    internal static bool IsCodeLine(string trimmed)
    {
        if (trimmed.Length == 0) return false;
        if (PromptLine.IsMatch(trimmed)) return true;
        if (BracesOnly.IsMatch(trimmed)) return true;
        if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("#!", StringComparison.Ordinal) || trimmed.StartsWith("<?", StringComparison.Ordinal))
            return true;
        // "x = 1;", "foo(1);", "if (a) {" - but not prose such as "Paris (France);"
        if (trimmed.EndsWith('{') && CodeChars.IsMatch(trimmed[..^1])) return true;
        if (trimmed.EndsWith(';') && CodeStatement.IsMatch(trimmed)) return true;
        return false;
    }

    public static ProtectedText Protect(string text)
    {
        bool letterTokens = text.Contains("[[") || text.Contains("]]");
        var tokens = new List<string>();
        var replaced = Inline.Replace(text, m =>
        {
            int i = tokens.Count;
            tokens.Add(m.Value);
            return letterTokens ? $"XQ{i}QX" : $"[[{i}]]";
        });
        return new ProtectedText(replaced, tokens, letterTokens);
    }

    public static ProtectedText NoProtection(string text) => new(text, [], false);

    private static IEnumerable<string> SplitLinesKeepEndings(string text)
    {
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                yield return text[start..(i + 1)];
                start = i + 1;
            }
        }
        if (start < text.Length) yield return text[start..];
    }
}
