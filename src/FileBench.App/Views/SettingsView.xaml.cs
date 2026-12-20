using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FileBench.App.Controls;
using FileBench.App.ViewModels;

namespace FileBench.App.Views;

/// <summary>The settings page: a section list on the left that follows the scrolling.</summary>
public partial class SettingsView : UserControl
{
    private bool _jumping;

    public SettingsView()
    {
        InitializeComponent();
        Patterns.ItemsSource = SettingsViewModel.ExcludedPatterns;
        Mark(0);
    }

    /// <summary>Opening the page starts at the top with the focus on the section list.</summary>
    public void Enter()
    {
        Scroll.ScrollToTop();
        Mark(0);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(Nav.Children[0] as Button));
    }

    public void Narrow(bool narrow)
    {
        NavColumn.Width = new GridLength(narrow ? 200 : 256);

        // The narrow column has no room for the arrow beside the words and the key.
        BackButton.Tag = narrow ? null : FindResource("Icon.Back");
        BackButton.FontSize = narrow ? 12 : 13;
    }

    private IReadOnlyList<FrameworkElement> Pages => Sections.Children.OfType<StackPanel>().ToList();

    private void Mark(int section)
    {
        for (var i = 0; i < Nav.Children.Count; i++)
        {
            Ui.SetIsOn(Nav.Children[i], i == section);
        }
    }

    private void OnSection(object sender, RoutedEventArgs e)
    {
        var index = Nav.Children.IndexOf((Button)sender);
        var top = Pages[index].TransformToVisual(Sections).Transform(default).Y;
        Mark(index);

        // The chosen section stays marked even when the page is too short to bring it to the top.
        var offset = Math.Min(top, Scroll.ScrollableHeight);
        if (Math.Abs(offset - Scroll.VerticalOffset) > 0.5)
        {
            _jumping = true;
            Scroll.ScrollToVerticalOffset(offset);
        }
    }

    // Checked, not a click command: a screen reader selects a choice without clicking it.
    private void OnChosen(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { DataContext: SettingOption { IsSelected: false } option, Tag: ICommand command })
        {
            command.Execute(option.Key);
        }
    }

    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange == 0)
        {
            return;
        }

        if (_jumping)
        {
            _jumping = false;
            return;
        }

        var pages = Pages;
        var current = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            if (pages[i].TransformToVisual(Scroll).Transform(default).Y <= 80)
            {
                current = i;
            }
        }

        Mark(Scroll.VerticalOffset >= Scroll.ScrollableHeight - 1 ? pages.Count - 1 : current);
    }
}
