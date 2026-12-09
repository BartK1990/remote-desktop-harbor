using Harbor.Windows.Ssh;

namespace Harbor.App;

/// <summary>
/// Entry point. ssh runs this exe as its <c>SSH_ASKPASS</c> helper, and Harbor's SSH terminal is this exe in a console;
/// neither may start WPF. SPEC FR-79, FR-83, ADR-0059, ADR-0060
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (AskPassClient.IsAskPassInvocation()) return AskPassClient.Run(args);
        // SPEC FR-83, ADR-0060: Harbor's own SSH terminal runs in a console process, without WPF.
        if (HarborTerminal.IsTerminalInvocation()) return HarborTerminal.Run();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
