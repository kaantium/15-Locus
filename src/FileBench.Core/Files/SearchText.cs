using System.Globalization;
using System.Text;

namespace FileBench.Core.Files;

/// <summary>
/// A text prepared for search, remembering where each character came from. İ, I, ı and i are one letter,
/// case is ignored, and composed and decomposed spellings are equal. Other diacritics count.
/// </summary>
internal sealed class SearchText
{
    private readonly string _folded;
    private readonly List<(int Start, int End)> _origin = [];

    public SearchText(string text)
    {
        var folded = new StringBuilder(text.Length);
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            var start = elements.ElementIndex;
            foreach (var c in Fold(element))
            {
                folded.Append(c);
                _origin.Add((start, start + element.Length));
            }
        }

        _folded = folded.ToString();
    }

    public static string[] Words(string query) =>
        new string(Fold(query).Select(c => IsWordPart(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public bool Contains(string word) => _folded.Contains(word, StringComparison.Ordinal);

    /// <summary>Every match of every word, overlapping and touching ones joined.</summary>
    public IReadOnlyList<TextSpan> Spans(IEnumerable<string> words)
    {
        var ranges = new List<(int Start, int End)>();
        foreach (var word in words)
        {
            for (var at = _folded.IndexOf(word, StringComparison.Ordinal);
                 at >= 0;
                 at = _folded.IndexOf(word, at + 1, StringComparison.Ordinal))
            {
                ranges.Add((_origin[at].Start, _origin[at + word.Length - 1].End));
            }
        }

        var spans = new List<TextSpan>();
        foreach (var (start, end) in ranges.OrderBy(r => r.Start))
        {
            if (spans.Count > 0 && start <= spans[^1].Start + spans[^1].Length)
            {
                var last = spans[^1];
                spans[^1] = last with { Length = Math.Max(last.Start + last.Length, end) - last.Start };
            }
            else
            {
                spans.Add(new TextSpan(start, end - start));
            }
        }

        return spans;
    }

    private static bool IsWordPart(char c) =>
        char.IsLetterOrDigit(c) || char.IsSurrogate(c)
        || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;

    private static IEnumerable<char> Fold(string text)
    {
        // NTFS allows unpaired surrogates, which Normalize rejects; runes replace them with U+FFFD.
        // U+FFFE is a noncharacter that Normalize also rejects on this runtime (verified by test), so it is replaced too.
        var valid = string.Concat(text.EnumerateRunes().Select(r => r.Value == 0xFFFE ? Rune.ReplacementChar : r));
        return valid.Normalize(NormalizationForm.FormC)
            .Select(c => c is 'İ' or 'I' or 'ı' ? 'i' : char.ToLowerInvariant(c));
    }
}
