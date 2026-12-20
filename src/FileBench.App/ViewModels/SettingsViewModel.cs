using FileBench.App.Localization;
using FileBench.App.Mvvm;
using FileBench.App.Services;

namespace FileBench.App.ViewModels;

/// <summary>One choice of a setting.</summary>
public sealed class SettingOption(string key) : ObservableObject
{
    private string _title = "";
    private string _note = "";
    private string _sample = "";
    private bool _isSelected;

    public string Key { get; } = key;

    public string Title { get => _title; internal set => Set(ref _title, value); }

    public string Note { get => _note; internal set => Set(ref _note, value); }

    public string Sample { get => _sample; internal set => Set(ref _sample, value); }

    public bool IsSelected { get => _isSelected; internal set => Set(ref _isSelected, value); }

    public override string ToString() => Note.Length > 0 ? $"{Title}, {Note}" : Title;
}

public sealed record ShortcutRow(string Label, IReadOnlyList<string> Keys);

/// <summary>The settings page. Only things that work are listed; choices apply at once and are remembered.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    /// <summary>What the folder scanner never lists, besides hidden and system files and links.</summary>
    public static IReadOnlyList<string> ExcludedPatterns { get; } =
        [".tmp", ".temp", ".crdownload", ".part", ".partial", ".download", ".opdownload", "~$*"];

    private readonly Loc _loc;
    private readonly Func<UserSettings, bool> _save;
    private readonly Action<bool?> _applyTheme;
    private readonly Action<bool> _applyMotion;
    private readonly Func<bool> _systemDark;
    private readonly string _version;
    private UserSettings _settings;
    private UserSettings _stored;
    private IReadOnlyList<ShortcutRow> _shortcuts = [];
    private bool _saveFailed;
    private string _versionText = "";

    public SettingsViewModel(
        Loc loc, UserSettings settings, Func<UserSettings, bool> save, Action<bool?> applyTheme,
        Action<bool> applyMotion, Func<bool> systemDark, string version = "", UserSettings? stored = null)
    {
        // What is shown may differ from what is kept (--lang, --theme); only a choice made here is written.
        _stored = stored ?? settings;
        (_loc, _settings, _save, _applyTheme, _applyMotion, _systemDark, _version) =
            (loc, settings, save, applyTheme, applyMotion, systemDark, version);
        ThemeCommand = new RelayCommand(p => ChooseTheme((string)p!));
        LanguageCommand = new RelayCommand(p => ChooseLanguage((string)p!));
        MotionCommand = new RelayCommand(p => ChooseMotion((string)p!));
        loc.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Loc.Culture))
            {
                Refresh();
            }
        };
        Refresh();
    }

    public IReadOnlyList<SettingOption> Themes { get; } =
        [new(UserSettings.System), new(UserSettings.Light), new(UserSettings.Dark)];

    public IReadOnlyList<SettingOption> Languages { get; } = [new(UserSettings.System), new("tr"), new("en")];

    public IReadOnlyList<SettingOption> Motions { get; } = [new(UserSettings.System), new("less")];

    public RelayCommand ThemeCommand { get; }

    public RelayCommand LanguageCommand { get; }

    public RelayCommand MotionCommand { get; }

    public IReadOnlyList<ShortcutRow> Shortcuts { get => _shortcuts; private set => Set(ref _shortcuts, value); }

    public UserSettings Current => _settings;

    /// <summary>The choice holds for this run but could not be written.</summary>
    public bool SaveFailed { get => _saveFailed; private set => Set(ref _saveFailed, value); }

    public string VersionText { get => _versionText; private set => Set(ref _versionText, value); }

    private void ChooseTheme(string key)
    {
        _settings = _settings with { Theme = key };
        _stored = _stored with { Theme = key };
        _applyTheme(_settings.DarkChoice);
        Keep();
    }

    private void ChooseLanguage(string key)
    {
        _settings = _settings with { Language = key == UserSettings.System ? null : key };
        _stored = _stored with { Language = _settings.Language };
        if (_settings.Language is { } language)
        {
            _loc.SetLanguage(language);
        }
        else
        {
            _loc.UseSystemLanguage();
        }

        Keep();
    }

    private void ChooseMotion(string key)
    {
        _settings = _settings with { ReduceMotion = key == "less" };
        _stored = _stored with { ReduceMotion = _settings.ReduceMotion };
        _applyMotion(_settings.ReduceMotion);
        Keep();
    }

    private void Keep()
    {
        SaveFailed = !_save(_stored);
        Refresh();
    }

    /// <summary>Also after Windows changes its own theme.</summary>
    public void Refresh()
    {
        var follow = _loc["FollowWindows"];
        Show(Themes[0], follow, _loc.Format("NowIs", _loc[_systemDark() ? "ThemeDark" : "ThemeLight"]));
        Show(Themes[1], _loc["ThemeLight"], _loc["DefaultChoice"]);
        Show(Themes[2], _loc["ThemeDark"], "");

        // Language names are written in their own language, each with its way of writing numbers and dates.
        const string turkish = "Bugün 14:12 · 2,3 MB · 18.12.2026";
        const string english = "Today 2:12 PM · 2.3 MB · 12/18/2026";
        var system = Loc.SystemLanguage == "tr";
        Show(Languages[0], follow, _loc.Format("NowIs", system ? "Türkçe" : "English"), system ? turkish : english);
        Show(Languages[1], "Türkçe", "", turkish);
        Show(Languages[2], "English", "", english);

        Show(Motions[0], follow, "");
        Show(Motions[1], _loc["MotionLess"], "");

        foreach (var option in Themes)
        {
            option.IsSelected = option.Key == _settings.Theme;
        }

        foreach (var option in Languages)
        {
            option.IsSelected = option.Key == (_settings.Language ?? UserSettings.System);
        }

        Motions[0].IsSelected = !_settings.ReduceMotion;
        Motions[1].IsSelected = _settings.ReduceMotion;

        ShortcutRow Row(string label, params string[] keys) => new(_loc[label], keys);
        Shortcuts =
        [
            Row("MoveHere", _loc["KeyMove"]), Row("LinkHere", _loc["KeyLink"]),
            Row("Hold", _loc["KeyHold"]), Row("Ignore", _loc["KeyIgnore"]),
            Row("PickOther", _loc["KeyPick"]), Row("Undo", "Z", "Ctrl+Z"),
            Row("KeyWalk", "↑", "↓"), Row("Settings", "Ctrl+,"), Row("KeyBack", "Esc"),
        ];
        VersionText = _version.Length == 0 ? "" : _loc.Format("VersionIs", _version);
    }

    private static void Show(SettingOption option, string title, string note, string sample = "")
    {
        option.Title = title;
        option.Note = note;
        option.Sample = sample;
    }
}
