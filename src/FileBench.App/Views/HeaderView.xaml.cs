using System.Windows.Controls;

namespace FileBench.App.Views;

public partial class HeaderView : UserControl
{
    public HeaderView()
    {
        InitializeComponent();
        // Narrow windows keep only the "decided" count, as designed.
        SizeChanged += (_, e) => Counts.Visibility =
            e.NewSize.Width < 1180 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }
}
