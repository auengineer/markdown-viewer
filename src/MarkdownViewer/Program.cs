using MarkdownViewer.App;
using MarkdownViewer.UI;

namespace MarkdownViewer;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var options = StartupOptions.Parse(args);

        // Opening a document belongs in the window the user already has open. This runs
        // before any UI is created, so a handed-off launch costs a pipe connection rather
        // than a second WebView2 and a second window.
        if (options.ShouldHandOff && InstanceChannel.TryHandOff(options.Files))
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(options));
    }
}
