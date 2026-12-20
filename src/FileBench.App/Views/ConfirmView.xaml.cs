using System.Windows.Controls;
using System.Windows.Input;

namespace FileBench.App.Views;

public partial class ConfirmView : UserControl
{
    public ConfirmView()
    {
        InitializeComponent();

        // Closed while a move runs; when it opens again the keyboard comes back to the safe answer.
        CancelButton.IsEnabledChanged += (_, e) =>
        {
            if (e.NewValue is true && IsVisible)
            {
                FocusCancel();
            }
        };
    }

    /// <summary>The question opens on the safe answer.</summary>
    public void FocusCancel() => Dispatcher.BeginInvoke(
        System.Windows.Threading.DispatcherPriority.Input, () => Keyboard.Focus(CancelButton));
}
