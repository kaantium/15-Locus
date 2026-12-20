using System.Globalization;
using System.Text.RegularExpressions;

namespace FileBench.App.Presentation;

public static partial class Sentences
{
    /// <summary>Fills a "{0}" pattern; the arguments become their own segments.</summary>
    public static IReadOnlyList<Segment> Fill(string pattern, params Segment[] arguments)
    {
        var segments = new List<Segment>();
        foreach (var part in Placeholder().Split(pattern))
        {
            if (part.Length == 0)
            {
                continue;
            }

            segments.Add(part[0] == '{' && int.TryParse(part.AsSpan(1, part.Length - 2), out var i) && i < arguments.Length
                ? arguments[i]
                : new Segment(part));
        }

        return segments;
    }

    /// <summary>Turkish question particle that follows a name: mı, mi, mu or mü.</summary>
    public static string TurkishQuestionParticle(string name)
    {
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        for (var i = name.Length - 1; i >= 0; i--)
        {
            switch (char.ToLower(name[i], turkish))
            {
                case 'a' or 'ı': return "mı";
                case 'e' or 'i': return "mi";
                case 'o' or 'u': return "mu";
                case 'ö' or 'ü': return "mü";
            }
        }

        return "mi";
    }

    [GeneratedRegex(@"(\{\d\})")]
    private static partial Regex Placeholder();
}
