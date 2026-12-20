using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FileBench.App.ViewModels;

namespace FileBench.App.Views;

/// <summary>Keys and clicks of the target list; what they do is decided by the view model.</summary>
public partial class PickerView : UserControl
{
    // True after the arrows: then Space ticks. After typing it is a space, as names have spaces.
    private bool _browsing = true;

    public PickerView()
    {
        InitializeComponent();
        Search.TextChanged += (_, _) => _browsing = Search.Text.Length == 0;
        Scrim.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource == Scrim)
            {
                Model?.ClosePicker();
            }
        };
    }

    private MainViewModel? Model => DataContext as MainViewModel;

    public void FocusSearch()
    {
        _browsing = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => Keyboard.Focus(Search));
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Model is { Picker: { } picker } model)
        {
            var typing = Search.IsKeyboardFocused;
            if (e.Key == Key.Escape)
            {
                model.ClosePicker();
                e.Handled = true;
            }
            else if (e.Key is Key.Up or Key.Down)
            {
                picker.Step(e.Key == Key.Up ? -1 : 1);
                _browsing = true;
                Reveal();
                e.Handled = true;
            }
            else if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (!e.IsRepeat && picker.Rows.LastOrDefault(r => r.Kind == PickKind.Browse) is { } browse)
                {
                    model.Choose(browse);
                }

                e.Handled = true;
            }
            else if (e.Key == Key.Space && typing && _browsing && picker.Current is { Kind: PickKind.Link } ticked)
            {
                picker.Toggle(ticked);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && typing)
            {
                if (!e.IsRepeat && picker.Current is { } current)
                {
                    model.Choose(current);
                }

                e.Handled = true;
            }
        }

        base.OnPreviewKeyDown(e);
    }

    private void Reveal()
    {
        if (Model?.Picker?.Current is { } current)
        {
            Rows.ScrollIntoView(current);
        }
    }

    private void OnRow(object sender, MouseButtonEventArgs e)
    {
        if (Model is not { Picker: { } picker } model || sender is not FrameworkElement { DataContext: PickRow row })
        {
            return;
        }

        // The tick box only ticks; the rest of the row takes it.
        for (var at = e.OriginalSource as DependencyObject; at is not null && at != sender; at = VisualTreeHelper.GetParent(at))
        {
            if (at is Border { Tag: "Box" })
            {
                picker.Toggle(row);
                return;
            }
        }

        picker.Current = row;
        model.Choose(row);
    }

    private void OnLink(object sender, RoutedEventArgs e) => Model?.LinkPicked();
}
