using Harbor.App.Infrastructure;
using System.Windows;

namespace Harbor.App.Views;

/// <summary>Asks for a name: a new folder or a rename in the SFTP explorer. SPEC FR-81</summary>
public partial class NameInputWindow : Window
{
    public NameInputWindow(string title, string label, string initial)
    {
        InitializeComponent();
        UiScaleService.Attach(this); // SPEC FR-77
        Title = title;
        Prompt.Text = label;
        NameBox.Text = initial;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            // A rename selects the name without its extension, like Explorer.
            var dot = initial.LastIndexOf('.');
            if (dot > 0) NameBox.Select(0, dot);
            else NameBox.SelectAll();
        };
    }

    public string? Result { get; private set; }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return;
        Result = NameBox.Text;
        DialogResult = true;
    }

    /// <summary>The name typed, or <c>null</c> when cancelled.</summary>
    public static string? Ask(Window? owner, string title, string label, string initial)
    {
        var window = new NameInputWindow(title, label, initial);
        if (owner is { IsLoaded: true }) window.Owner = owner;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return window.ShowDialog() == true ? window.Result : null;
    }
}
