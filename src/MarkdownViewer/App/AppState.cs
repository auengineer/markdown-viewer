namespace MarkdownViewer.App;

/// <summary>
/// Everything persisted between sessions. Shared by every window in every process.
/// </summary>
internal sealed class AppState
{
    public List<string> Recent { get; set; } = [];
    public List<string> Favorites { get; set; } = [];
    public Preferences Preferences { get; set; } = new();
    public WindowBounds? Window { get; set; }
}

internal sealed class Preferences
{
    /// <summary>Launched for the Edit action. Notepad by default; any editor works.</summary>
    public string EditorCommand { get; set; } = "notepad.exe";

    /// <summary>Reload changed files silently instead of prompting.</summary>
    public bool AutoReload { get; set; }

    public bool ShowOutline { get; set; } = true;
}

internal sealed class WindowBounds
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }
}
