using Harbor.App.Infrastructure;
using System.Windows;

namespace Harbor.App.Views;

/// <summary>
/// Asks for something ssh prompts for that the stored secret does not answer: a one-time code, the password again after a
/// wrong one. The answer is masked and never logged. SPEC FR-79, NFR-12
/// </summary>
public partial class SshPromptWindow : Window
{
    public SshPromptWindow(string entryName, string prompt)
    {
        InitializeComponent();
        UiScaleService.Attach(this); // SPEC FR-77
        EntryName.Text = entryName;
        Prompt.Text = prompt;
        Loaded += (_, _) => Answer.Focus();
    }

    public string? AnswerText { get; private set; }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        AnswerText = Answer.Password;
        DialogResult = true;
    }
}
