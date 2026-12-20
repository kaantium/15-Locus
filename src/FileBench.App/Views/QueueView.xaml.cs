using System.Windows.Controls;

namespace FileBench.App.Views;

public partial class QueueView : UserControl
{
    public QueueView() => InitializeComponent();

    public ListBox List => Files;
}
