using System.Windows;
using System.Windows.Controls;
using FileBench.App.ViewModels;

namespace FileBench.App.Views;

public partial class StageView : UserControl
{
    public StageView() => InitializeComponent();

    /// <summary>Where focus returns after the confirmation closes.</summary>
    public void FocusMove() => Dispatcher.BeginInvoke(
        System.Windows.Threading.DispatcherPriority.Input, () => MoveButton.Focus());

    // Pointing at a reason, by mouse or keyboard, lights its mark in the file name.
    private void OnReasonEnter(object sender, RoutedEventArgs e) => Light(sender, true);

    private void OnReasonLeave(object sender, RoutedEventArgs e) => Light(sender, false);

    private void Light(object sender, bool on)
    {
        if (sender is FrameworkElement { DataContext: ReasonViewModel reason }
            && DataContext is MainViewModel { Stage: { } stage })
        {
            stage.LitMark = on ? reason.Mark : 0;
        }
    }
}
