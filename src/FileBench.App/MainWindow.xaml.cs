using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FileBench.App.Controls;
using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;

namespace FileBench.App;

/// <summary>View concerns only: keys, focus, window material and narrow layouts.</summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ThemeService _theme;
    private bool _keyRepeats;

    public MainWindow(MainViewModel viewModel, ThemeService theme)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        _theme = theme;
        Wires.Root = Work;
        Wires.Queue = QueuePane.List;

        theme.Changed += OnThemeChanged;
        Loc.Instance.PropertyChanged += OnLanguageChanged;
        viewModel.PropertyChanged += OnViewModelChanged;
        SourceInitialized += (_, _) => WindowBackdrop.Apply(this, _theme.IsDark);
        Loaded += (_, _) => FocusQueue();
        Activated += (_, _) => _viewModel.Recheck();
        SizeChanged += (_, _) => Fit();
        Closed += (_, _) =>
        {
            theme.Changed -= OnThemeChanged;
            Loc.Instance.PropertyChanged -= OnLanguageChanged;
        };
        ShowTheme();
        ShowLanguage();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        _keyRepeats = e.IsRepeat;
        if (_viewModel.IsConfirmOpen)
        {
            if (e.Key == Key.Escape)
            {
                _viewModel.CloseConfirm();
                e.Handled = true;
            }
        }
        else if (e.Key is Key.Up or Key.Down && Keyboard.Modifiers == ModifierKeys.None)
        {
            var inQueue = QueuePane.List.IsKeyboardFocusWithin;
            _viewModel.MoveSelection(e.Key == Key.Up ? -1 : 1);
            if (inQueue)
            {
                FocusQueue();
            }

            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    // Letters come as text, so they work on any keyboard layout.
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        if (!_viewModel.IsConfirmOpen && e.Text.Length == 1)
        {
            var queueHadFocus = QueuePane.List.IsKeyboardFocusWithin;

            // A held key never decides twice.
            e.Handled = _keyRepeats
                ? e.Text.Length == 1 && char.IsLetter(e.Text[0])
                : _viewModel.HandleLetter(e.Text[0]);
            if (e.Handled && queueHadFocus && !_viewModel.IsConfirmOpen)
            {
                FocusQueue();
            }
        }

        base.OnPreviewTextInput(e);
    }

    private void FocusQueue() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
    {
        var list = QueuePane.List;
        if (list.SelectedItem is not { } selected || _viewModel.IsConfirmOpen)
        {
            return;
        }

        list.ScrollIntoView(selected);
        list.UpdateLayout();
        (list.ItemContainerGenerator.ContainerFromItem(selected) as ListBoxItem)?.Focus();
    });

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConfirmOpen))
        {
            if (_viewModel.IsConfirmOpen)
            {
                Confirm.FocusCancel();
            }
            else
            {
                StagePane.FocusMove();
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.Selected))
        {
            // Checked after the buttons have updated: a focused control may have just been disabled
            // or removed, which would leave the keyboard nowhere.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
            {
                if (!_viewModel.IsConfirmOpen && Keyboard.FocusedElement is null or Window or ListBox)
                {
                    FocusQueue();
                }
            });
        }
    }

    private void OnToggleTheme(object sender, RoutedEventArgs e) => _theme.Toggle();

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        ShowTheme();
        WindowBackdrop.Apply(this, _theme.IsDark);
    }

    private void ShowTheme()
    {
        ThemeButton.Tag = FindResource(_theme.IsDark ? "Icon.Sun" : "Icon.Moon");
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Loc.Culture))
        {
            ShowLanguage();
        }
    }

    private void ShowLanguage()
    {
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(Loc.Instance.Culture.IetfLanguageTag);
        foreach (var (chip, on) in new[] { (TrChip, Loc.Instance.IsTurkish), (EnChip, !Loc.Instance.IsTurkish) })
        {
            chip.SetResourceReference(Border.BackgroundProperty, on ? "Brush.Ink" : "Brush.Glass");
            ((TextBlock)chip.Child).SetResourceReference(TextBlock.ForegroundProperty, on ? "Brush.Bg" : "Brush.Mute");
        }
    }

    // Below 1340 x 780 the side columns and headings shrink; the gap for the ray stays wide enough.
    private void Fit()
    {
        var narrow = ActualWidth < 1340;
        RailColumn.Width = new GridLength(narrow ? 68 : 76);
        QueueColumn.Width = new GridLength(narrow ? 262 : 316);
        StationColumn.Width = new GridLength(narrow ? 248 : 304);
        GapLeft.Width = GapRight.Width = new GridLength(narrow ? 40 : 56);
        Ui.SetIsOn(this, narrow || ActualHeight < 780);
    }
}
