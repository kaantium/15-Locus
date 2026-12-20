using System.Globalization;
using System.Text;

namespace FileBench.Core.Suggestions;

/// <summary>
/// Culture-independent folding for matching: İ, I, ı and i are equal, diacritics are ignored.
/// Terms match whole tokens only.
/// </summary>
internal static class NameTokens
{
    public static string[] Split(string text)
    {
        // NTFS allows unpaired surrogates, which Normalize rejects; runes replace them with U+FFFD.
        var valid = string.Concat(text.EnumerateRunes());
        var folded = new StringBuilder(valid.Length);
        foreach (var c in valid.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            folded.Append(c == 'ı' ? 'i' : char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return folded.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    public static bool Contains(string[] tokens, string term)
    {
        var wanted = Split(term);
        return wanted.Length > 0 && tokens.AsSpan().IndexOf(wanted.AsSpan()) >= 0;
    }
}
