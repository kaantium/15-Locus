using System.Windows.Controls;
using System.Windows.Input;

namespace FileBench.App.Views;

public partial class ConfirmView : UserControl
{
    public ConfirmView() => InitializeComponent();

    /// <summary>The question opens on the safe answer.</summary>
    public void FocusCancel() => Dispatcher.BeginInvoke(
        System.Windows.Threading.DispatcherPriority.Input, () => Keyboard.Focus(CancelButton));
}
