using Harbor.Windows.Ssh;

namespace Harbor.App;

/// <summary>
/// Entry point. ssh runs this exe as its <c>SSH_ASKPASS</c> helper; that must not start WPF or a window.
/// SPEC FR-78, ADR-0057
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (AskPassClient.IsAskPassInvocation()) return AskPassClient.Run(args);

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
