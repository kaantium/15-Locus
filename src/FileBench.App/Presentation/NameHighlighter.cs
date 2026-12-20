using System.Text.RegularExpressions;

namespace FileBench.App.Presentation;

public static class NameHighlighter
{
    /// <summary>
    /// Marks where each term sits in a file name, so a reason can point at it. Display only: matching is
    /// done by the suggestion engine. A term that cannot be located is simply not marked.
    /// </summary>
    public static IReadOnlyList<Segment> Mark(string name, IReadOnlyList<(string Term, int Number)> terms)
    {
        var folded = Fold(name);
        var spans = new List<(int Start, int Length, int Number)>();
        foreach (var (term, number) in terms)
        {
            var words = Fold(term).Split([' ', '_', '-', '.'], StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                continue;
            }

            var pattern = string.Join(@"[\W_]*", words.Select(Regex.Escape));
            var match = Regex.Match(folded, pattern, RegexOptions.CultureInvariant);
            if (match.Success && !spans.Any(s => match.Index < s.Start + s.Length && s.Start < match.Index + match.Length))
            {
                spans.Add((match.Index, match.Length, number));
            }
        }

        var segments = new List<Segment>();
        var at = 0;
        foreach (var (start, length, number) in spans.OrderBy(s => s.Start))
        {
            if (start > at)
            {
                segments.Add(new Segment(name[at..start]));
            }

            segments.Add(new Segment(name.Substring(start, length), SegmentKind.Mark, number));
            at = start + length;
        }

        if (at < name.Length)
        {
            segments.Add(new Segment(name[at..]));
        }

        return segments;
    }

    // One char in, one char out, so match positions are valid in the original name.
    private static string Fold(string text) => string.Create(text.Length, text, static (buffer, source) =>
    {
        for (var i = 0; i < source.Length; i++)
        {
            buffer[i] = source[i] switch
            {
                'İ' or 'I' or 'ı' => 'i',
                var c => char.ToLowerInvariant(c),
            };
        }
    });
}
