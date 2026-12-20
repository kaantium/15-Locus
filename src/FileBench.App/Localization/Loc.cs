using System.Globalization;
using System.Resources;
using FileBench.App.Mvvm;

namespace FileBench.App.Localization;

/// <summary>Texts of the selected language. Bindings on the indexers refresh when the language changes.</summary>
public sealed class Loc : ObservableObject
{
    private static readonly ResourceManager Resources = new("FileBench.App.Localization.Strings", typeof(Loc).Assembly);
    private CultureInfo _culture;

    // Declared before Instance, which reads it while being built.
    /// <summary>The language of Windows, as it was when the application started.</summary>
    public static string SystemLanguage { get; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    public Loc(string? language = null)
    {
        FollowsSystem = language is null;
        _culture = CultureFor(language ?? SystemLanguage);
        Upper = new UpperTexts(this);
    }

    /// <summary>The instance the views bind to.</summary>
    public static Loc Instance { get; } = new();

    public CultureInfo Culture => _culture;

    public bool IsTurkish => _culture.TwoLetterISOLanguageName == "tr";

    public UpperTexts Upper { get; }

    public string this[string key] => Resources.GetString(key, _culture) ?? "!" + key;

    public bool FollowsSystem { get; private set; }

    public void UseSystemLanguage()
    {
        SetLanguage(SystemLanguage);
        FollowsSystem = true;
    }

    public void SetLanguage(string language)
    {
        FollowsSystem = false;
        _culture = CultureFor(language);
        Raise(nameof(Culture));
        Raise(nameof(IsTurkish));
        Raise(nameof(Upper));
        Raise("Item[]");
    }

    public void Toggle() => SetLanguage(IsTurkish ? "en" : "tr");

    public string Format(string key, params object[] args) => string.Format(_culture, this[key], args);

    private static CultureInfo CultureFor(string language) =>
        CultureInfo.GetCultureInfo(language.StartsWith("tr", StringComparison.OrdinalIgnoreCase) ? "tr-TR" : "en-US");

    /// <summary>Capital labels, cased with the selected culture so Turkish dotted i stays dotted.</summary>
    public sealed class UpperTexts(Loc owner)
    {
        public string this[string key] => owner[key].ToUpper(owner.Culture);
    }
}
