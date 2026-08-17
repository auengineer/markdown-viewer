namespace MarkdownViewer.App;

/// <summary>
/// Command line for one window. Tear-off re-launches the executable with
/// <c>--new-window &lt;path&gt; --scroll &lt;offset&gt;</c> so the document reopens
/// in a fresh process exactly where the user left it.
/// </summary>
internal sealed record StartupOptions(
    IReadOnlyList<string> Files,
    double InitialScroll,
    Point? Location,
    bool ForceNewWindow)
{
    /// <summary>
    /// Whether this launch should try to hand its files to a window that is already open.
    /// Opening a document is the common case and belongs in the existing window; tear-off
    /// passes <c>--new-window</c> precisely because it needs a separate process.
    /// </summary>
    public bool ShouldHandOff => Files.Count > 0 && !ForceNewWindow;

    public static StartupOptions Parse(string[] args)
    {
        var files = new List<string>();
        var scroll = 0d;
        Point? location = null;
        var forceNewWindow = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--new-window":
                    forceNewWindow = true;
                    break;

                case "--scroll" when i + 1 < args.Length:
                    double.TryParse(args[++i], System.Globalization.CultureInfo.InvariantCulture, out scroll);
                    break;

                // Where the tab was dropped, so the new window appears under the cursor.
                case "--at" when i + 1 < args.Length:
                    var parts = args[++i].Split(',');
                    if (parts.Length == 2 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var y))
                    {
                        location = new Point(x, y);
                    }

                    break;

                default:
                    if (!arg.StartsWith('-'))
                    {
                        files.Add(AppStateStore.Normalize(arg));
                    }

                    break;
            }
        }

        return new StartupOptions(files, scroll, location, forceNewWindow);
    }
}
