using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
    private FrameworkElement? _invoker;
    private string _peek = "";

    public MainWindow(MainViewModel viewModel, ThemeService theme)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        _theme = theme;
        TitleBar.Attach(this);
        viewModel.BrowseFolder = BrowseFolder;
        AddHandler(MouseMoveEvent, new MouseEventHandler((_, e) => PointAt(e.OriginalSource)), true);
        AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, e) =>
        {
            // Only keyboard focus previews; focus left behind by a click does not.
            PointAt(InputManager.Current.MostRecentInputDevice is KeyboardDevice ? e.NewFocus : null);
        }), true);
        MouseLeave += (_, _) => PointAt(null);
        Wires.Root = Work;
        Wires.Queue = QueuePane.List;
        Carry.Attach(this, viewModel, Wires, StagePane);
        var opened = DateTime.UtcNow.AddSeconds(3);
        viewModel.Queue.CollectionChanged += (_, e) => Land(e, opened);
        Deactivated += (_, _) => Wires.Alive = false;

        theme.Changed += OnThemeChanged;
        Loc.Instance.PropertyChanged += OnLanguageChanged;
        viewModel.PropertyChanged += OnViewModelChanged;
        SourceInitialized += (_, _) => WindowBackdrop.Apply(this, _theme.IsDark);
        Loaded += (_, _) => FocusQueue();
        Activated += (_, _) =>
        {
            Wires.Alive = true;
            _viewModel.Recheck();
        };
        SizeChanged += (_, _) => Fit();
        Closed += (_, _) =>
        {
            theme.Changed -= OnThemeChanged;
            Loc.Instance.PropertyChanged -= OnLanguageChanged;
        };
        ShowLanguage();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        _keyRepeats = e.IsRepeat;

        // A held Enter or Space never presses twice; nothing is pressed behind a running move.
        // A text box keeps its repeated Space and Enter: typing a run of spaces must work.
        if (_viewModel.IsMoving || (e.IsRepeat && (e.Key is Key.Enter or Key.Space) && Keyboard.FocusedElement is not TextBox))
        {
            e.Handled = true;
            return;
        }

        // An open list handles its own keys.
        if (_viewModel.IsPickerOpen)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        if (Carry.IsCarrying)
        {
            // While a file is held, only Esc does anything.
            if (e.Key == Key.Escape)
            {
                Carry.Cancel();
            }

            e.Handled = true;
            return;
        }

        // Ctrl+F opens the search; while it is open its text box takes the keys, and Esc steps out of it.
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_viewModel.CanOpenSearch)
            {
                _viewModel.OpenSearchCommand.Execute(null);
            }
            else if (_viewModel.IsSearchOpen)
            {
                SearchPane.FocusQuery();
            }

            e.Handled = true;
            return;
        }

        if (_viewModel.IsSearchOpen)
        {
            if (e.Key == Key.Escape)
            {
                _viewModel.Search.EscapeCommand.Execute(null);
                e.Handled = true;
                return;
            }

            base.OnPreviewKeyDown(e);
            return;
        }

        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _viewModel.OpenSettingsCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // The settings page keeps the arrows and letters to itself; Esc leaves it.
        if (_viewModel.IsSettingsOpen)
        {
            if (e.Key == Key.Escape)
            {
                _viewModel.CloseSettingsCommand.Execute(null);
                e.Handled = true;
            }

            base.OnPreviewKeyDown(e);
            return;
        }

        if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && !(Keyboard.FocusedElement is TextBox))
        {
            if (!e.IsRepeat)
            {
                var inQueue = QueuePane.List.IsKeyboardFocusWithin;
                _viewModel.Undo();
                if (inQueue)
                {
                    FocusQueue();
                }
            }

            e.Handled = true;
        }
        else if (_viewModel.IsConfirmOpen)
        {
            if (e.Key == Key.Escape)
            {
                _viewModel.CloseConfirm();
                e.Handled = true;
            }
        }
        else if (e.Key is Key.Up or Key.Down && Keyboard.Modifiers == ModifierKeys.None && !(Keyboard.FocusedElement is TextBox))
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
        // A text field that has the focus takes its letters; the queue does not see them.
        if (!_viewModel.IsConfirmOpen && !_viewModel.IsPickerOpen && !_viewModel.IsSearchOpen && !Carry.IsCarrying
            && !(Keyboard.FocusedElement is TextBox) && e.Text.Length == 1)
        {
            var queueHadFocus = QueuePane.List.IsKeyboardFocusWithin;

            // A held key never decides twice.
            e.Handled = _keyRepeats
                ? e.Text.Length == 1 && char.IsLetter(e.Text[0])
                : _viewModel.HandleLetter(e.Text[0]);
            if (e.Handled && queueHadFocus)
            {
                FocusQueue();
            }
        }

        base.OnPreviewTextInput(e);
    }

    private void FocusQueue() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
    {
        var list = QueuePane.List;
        if (_viewModel.IsConfirmOpen || _viewModel.IsPickerOpen)
        {
            return;
        }

        if (list.SelectedItem is not { } selected)
        {
            // Nothing left in the list: the letters, Z among them, still have to reach the window.
            Keyboard.Focus(this);
            return;
        }

        list.ScrollIntoView(selected);
        list.UpdateLayout();
        (list.ItemContainerGenerator.ContainerFromItem(selected) as ListBoxItem)?.Focus();
    });

    // A move in progress is finished before the window goes.
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = _viewModel.IsMoving;
        base.OnClosing(e);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsSettingsOpen))
        {
            if (_viewModel.IsSettingsOpen)
            {
                RememberFocus();
                PointAt(null);
                SettingsPane.Enter();
            }
            else
            {
                RestoreFocus();
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.IsSearchOpen))
        {
            if (_viewModel.IsSearchOpen)
            {
                RememberFocus();
                PointAt(null);
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, SearchPane.FocusQuery);
            }
            else
            {
                // Back to the inbox list, where the search may have chosen a file.
                FocusQueue();
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.IsPickerOpen))
        {
            if (_viewModel.IsPickerOpen)
            {
                RememberFocus();
                PointAt(null);
                Picker.FocusSearch();
            }
            else
            {
                RestoreFocus();
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.IsConfirmOpen))
        {
            if (_viewModel.IsConfirmOpen)
            {
                RememberFocus();
                PointAt(null);
                Confirm.FocusCancel();
            }
            else
            {
                RestoreFocus();
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.Selected))
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, Unfold);
            // Checked after the buttons have updated: a focused control may have just been disabled
            // or removed, which would leave the keyboard nowhere.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
            {
                if (Keyboard.FocusedElement is null or Window or ListBox)
                {
                    FocusQueue();
                }
            });
        }
    }

    // Where the keyboard goes back to when a dialog closes: the control that opened it.
    private void RememberFocus()
    {
        if (_invoker is null && Keyboard.FocusedElement is FrameworkElement element
            && !Picker.IsKeyboardFocusWithin && !Confirm.IsKeyboardFocusWithin)
        {
            _invoker = element;
        }
    }

    // Deferred: choosing a folder closes the list and opens the question in one go.
    private void RestoreFocus() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
    {
        if (_viewModel.IsConfirmOpen || _viewModel.IsPickerOpen || _viewModel.IsSettingsOpen)
        {
            return;
        }

        var invoker = _invoker;
        _invoker = null;
        if (invoker is not (null or ListBoxItem) && invoker.IsVisible && invoker.IsEnabled && invoker.Focus())
        {
            return;
        }

        FocusQueue();
    });

    private string? BrowseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Loc.Instance["PickBrowse"],
            InitialDirectory = System.IO.Path.GetDirectoryName(_viewModel.WatchedPath) ?? "",
        };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    // Pointing at a decision shows what it would do to the preview and the ray.
    private void PointAt(object? source)
    {
        var peek = "";
        for (var at = source as DependencyObject; at is not null && peek.Length == 0 && !Carry.IsCarrying;
             at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is Button { IsEnabled: true })
            {
                peek = Motion.GetPeek(at);
            }
        }

        if (peek == _peek)
        {
            return;
        }

        _peek = peek;
        Wires.Peek = peek;
        if (Wires.Anchored("Preview") is not { } preview)
        {
            return;
        }

        var scale = new ScaleTransform();
        var shift = new TranslateTransform();
        preview.RenderTransformOrigin = new Point(0.5, 0.5);
        preview.RenderTransform = new TransformGroup { Children = { scale, shift } };
        preview.Opacity = peek == "ignore" ? 0.4 : 1;
        if (peek == "move")
        {
            (scale.ScaleX, scale.ScaleY, shift.X) = (0.975, 0.975, 18);
            Motion.Play(scale, ScaleTransform.ScaleXProperty, 1, 0.975, 300);
            Motion.Play(scale, ScaleTransform.ScaleYProperty, 1, 0.975, 300);
            Motion.Play(shift, TranslateTransform.XProperty, 0, 18, 300);
        }
    }

    // A newly chosen file opens from the top and its row steps forward.
    private void Unfold()
    {
        if (!Motion.Enabled || Carry.IsCarrying)
        {
            return;
        }

        if (Wires.Anchored("Preview") is { ActualHeight: > 0 } preview)
        {
            var clip = new RectangleGeometry();
            var open = new Rect(-30, -30, preview.ActualWidth + 60, preview.ActualHeight + 60);
            var animation = new RectAnimation(new Rect(open.X, open.Y, open.Width, 0), open, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new CubicEase(),
            };
            animation.Completed += (_, _) => preview.Clip = null;
            preview.Clip = clip;
            clip.BeginAnimation(RectangleGeometry.RectProperty, animation);
        }

        if (Row(QueuePane.List.SelectedItem) is { } row)
        {
            var shift = new TranslateTransform();
            row.RenderTransform = shift;
            Motion.Play(shift, TranslateTransform.XProperty, -7, 0, 220, new BackEase());
        }
    }

    // A file that arrives while the window is open lands in the list from above.
    private void Land(NotifyCollectionChangedEventArgs e, DateTime opened)
    {
        if (e.Action != NotifyCollectionChangedAction.Add
            || e.NewItems?[0] is not FileItemViewModel item || item.Record.FirstSeenUtc < opened || !Motion.Enabled)
        {
            return;
        }

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (Row(item) is not { } row)
            {
                return;
            }

            var shift = new TranslateTransform();
            row.RenderTransform = shift;
            Motion.Play(shift, TranslateTransform.YProperty, -14, 0, 500, new BackEase());
            Motion.Play(row, OpacityProperty, 0, 1, 500);
        });
    }

    private ListBoxItem? Row(object? item) =>
        item is null ? null : QueuePane.List.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem;

    private void OnThemeChanged(object? sender, EventArgs e) => WindowBackdrop.Apply(this, _theme.IsDark);

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Loc.Culture))
        {
            ShowLanguage();
        }
    }

    private void ShowLanguage() =>
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(Loc.Instance.Culture.IetfLanguageTag);

    // Below 1340 x 780 the side columns and headings shrink; the gap for the ray stays wide enough.
    private void Fit()
    {
        var narrow = ActualWidth < 1340;
        RailColumn.Width = new GridLength(narrow ? 68 : 76);
        QueueColumn.Width = new GridLength(narrow ? 240 : 288);
        StationColumn.Width = new GridLength(narrow ? 290 : 320);
        SettingsPane.Narrow(narrow);
        GapLeft.Width = GapRight.Width = new GridLength(narrow ? 34 : 48);
        Ui.SetIsOn(this, narrow || ActualHeight < 780);
    }
}
