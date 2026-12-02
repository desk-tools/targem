using System.Text;
using System.Text.RegularExpressions;

namespace Targem.Core;

/// <summary>
/// Splits text into chunks that fit an engine's request limit, preferring line,
/// then sentence, then word boundaries. Concatenating the chunks returns the input.
/// </summary>
public static class TextChunker
{
    private static readonly Regex SentenceEnd = new(@"(?<=[.!?…:;])\s+", RegexOptions.Compiled);

    public static List<string> Split(string text, int maxUnits, bool measureUtf8Bytes)
    {
        if (maxUnits < 16) throw new ArgumentOutOfRangeException(nameof(maxUnits));
        int Measure(string s) => measureUtf8Bytes ? Encoding.UTF8.GetByteCount(s) : s.Length;

        var chunks = new List<string>();
        if (string.IsNullOrEmpty(text)) return chunks;
        if (Measure(text) <= maxUnits)
        {
            chunks.Add(text);
            return chunks;
        }

        var current = new StringBuilder();
        void Flush()
        {
            if (current.Length > 0) { chunks.Add(current.ToString()); current.Clear(); }
        }
        void Add(string piece)
        {
            if (current.Length > 0 && Measure(current.ToString()) + Measure(piece) > maxUnits) Flush();
            current.Append(piece);
        }

        foreach (var line in SplitKeep(text, '\n'))
        {
            if (Measure(line) <= maxUnits) { Add(line); continue; }

            foreach (var sentence in SplitSentences(line))
            {
                if (Measure(sentence) <= maxUnits) { Add(sentence); continue; }
                foreach (var hard in HardSplit(sentence, maxUnits, Measure)) Add(hard);
            }
        }
        Flush();
        return chunks;
    }

    private static IEnumerable<string> SplitKeep(string text, char sep)
    {
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == sep)
            {
                yield return text[start..(i + 1)];
                start = i + 1;
            }
        }
        if (start < text.Length) yield return text[start..];
    }

    private static IEnumerable<string> SplitSentences(string line)
    {
        int start = 0;
        foreach (Match m in SentenceEnd.Matches(line))
        {
            int end = m.Index + m.Length; // keep the whitespace with the previous sentence
            yield return line[start..end];
            start = end;
        }
        if (start < line.Length) yield return line[start..];
    }

    private static IEnumerable<string> HardSplit(string s, int max, Func<string, int> measure)
    {
        int pos = 0;
        while (pos < s.Length)
        {
            int len = Math.Min(s.Length - pos, max);
            while (len > 1 && measure(s.Substring(pos, len)) > max) len--;
            if (pos + len < s.Length)
            {
                int ws = s.LastIndexOf(' ', pos + len - 1, len);
                if (ws > pos + len / 2) len = ws - pos + 1;
                // never cut a surrogate pair
                if (len > 1 && char.IsHighSurrogate(s[pos + len - 1])) len--;
            }
            yield return s.Substring(pos, len);
            pos += len;
        }
    }
}
