using System.Windows.Controls;

namespace FileBench.App.Views;

/// <summary>The search screen. Only focus is handled here; searching is in the view model.</summary>
public partial class SearchView : UserControl
{
    public SearchView()
    {
        InitializeComponent();

        // The question about an unsaved draft takes focus on "keep editing"; when it closes, the note goes back to the editor.
        DraftAsk.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                KeepDraft.Focus();
            }
            else if (NoteBox.IsVisible)
            {
                NoteBox.Focus();
            }
        };
    }

    /// <summary>Puts the caret in the query, after any text an earlier search left behind.</summary>
    public void FocusQuery()
    {
        Query.Focus();
        Query.SelectAll();
    }
}
