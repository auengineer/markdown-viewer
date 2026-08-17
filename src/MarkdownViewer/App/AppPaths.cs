namespace MarkdownViewer.App;

/// <summary>
/// Filesystem locations the application owns.
/// </summary>
internal static class AppPaths
{
    private const string FolderName = "MarkdownViewer";

    /// <summary>Roaming: user state worth carrying between machines.</summary>
    public static string StateDirectory { get; } = EnsureDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName));

    public static string StateFile { get; } = Path.Combine(StateDirectory, "state.json");

    /// <summary>
    /// Local: the WebView2 cache, which is large and machine-specific.
    /// Every process points at this one folder on purpose — that is what lets Windows
    /// reuse a single browser process across all windows instead of starting one per
    /// torn-off window.
    /// </summary>
    public static string WebViewDataDirectory { get; } = EnsureDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName, "WebView2"));

    /// <summary>
    /// One marker file per running window, named after its process id. Local rather than
    /// roaming: which windows are open is a fact about this machine right now.
    /// </summary>
    public static string InstancesDirectory { get; } = EnsureDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName, "Instances"));

    private static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }
}
