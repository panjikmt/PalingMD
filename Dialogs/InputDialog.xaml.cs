using System.Windows;

namespace PalingMD.Dialogs;

public partial class InputDialog : Window
{
    public string Value { get; private set; }

    private InputDialog(string title, string prompt, string initial, string hint)
    {
        InitializeComponent();
        Title = title;
        PromptText.Text = prompt;
        ValueBox.Text = initial ?? "";
        HintText.Text = hint ?? "";
        ValueBox.SelectAll();
        Loaded += (_, _) => ValueBox.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Value = ValueBox.Text;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    /// <summary>Show a small single-field dialog. Returns null when cancelled.</summary>
    public static string Show(Window owner, string title, string prompt, string initial = "", string hint = null)
    {
        var dlg = new InputDialog(title, prompt, initial, hint) { Owner = owner };
        return dlg.ShowDialog() == true ? dlg.Value : null;
    }
}
