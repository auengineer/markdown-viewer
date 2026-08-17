using System.ComponentModel;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MarkdownViewer.Rendering;

namespace MarkdownViewer.Documents;

/// <summary>
/// One open document: its text, its rendered output, and a watcher that notices when
/// something else edits the file.
/// </summary>
internal sealed class MarkdownFile : IDisposable
{
    private const int DebounceMilliseconds = 300;
    private const int MaxReadAttempts = 5;

    private readonly FileSystemWatcher watcher;
    private readonly System.Windows.Forms.Timer debounce;
    private byte[] contentHash = [];
    private int readAttempts;

    private MarkdownFile(string path, ISynchronizeInvoke synchronizer)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        Directory = System.IO.Path.GetDirectoryName(path) ?? Environment.CurrentDirectory;
        Html = string.Empty;
        Outline = [];

        debounce = new System.Windows.Forms.Timer { Interval = DebounceMilliseconds };
        debounce.Tick += OnDebounceElapsed;

        watcher = new FileSystemWatcher(Directory, Name)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            // Marshals events onto the UI thread, so the debounce timer below is safe to
            // touch from the handlers.
            SynchronizingObject = synchronizer,
        };
        watcher.Changed += OnFileTouched;
        watcher.Created += OnFileTouched;
        watcher.Renamed += OnFileTouched;
    }

    public string Path { get; }

    public string Name { get; }

    public string Directory { get; }

    public string Html { get; private set; }

    public IReadOnlyList<OutlineEntry> Outline { get; private set; }

    /// <summary>Last known scroll offset, so tab switches and tear-off resume in place.</summary>
    public double Scroll { get; set; }

    public bool IsFavorite { get; set; }

    /// <summary>The file changed on disk and the user has not decided what to do yet.</summary>
    public bool IsStale { get; private set; }

    public event EventHandler? ChangedOnDisk;

    public static MarkdownFile Open(string path, ISynchronizeInvoke synchronizer)
    {
        var file = new MarkdownFile(System.IO.Path.GetFullPath(path), synchronizer);
        file.Reload();
        file.watcher.EnableRaisingEvents = true;
        return file;
    }

    /// <summary>Re-reads and re-renders from disk, clearing the stale flag.</summary>
    public void Reload()
    {
        IsStale = false;

        if (!TryRead(out var text, out var hash))
        {
            Html = RenderError($"Could not read {Name}.");
            Outline = [];
            return;
        }

        contentHash = hash;
        var rendered = DocumentRenderer.Render(text, Directory);
        Html = rendered.Html;
        Outline = rendered.Outline;
    }

    private void OnFileTouched(object sender, FileSystemEventArgs e)
    {
        // Editors emit several events for one save — write, size, attributes — so wait
        // for the burst to settle before reading.
        readAttempts = 0;
        debounce.Stop();
        debounce.Start();
    }

    private void OnDebounceElapsed(object? sender, EventArgs e)
    {
        debounce.Stop();

        if (!TryRead(out _, out var hash))
        {
            // Usually the editor still holds the write lock. Come back shortly rather
            // than blocking the UI thread waiting for it.
            if (++readAttempts < MaxReadAttempts)
            {
                debounce.Start();
            }

            return;
        }

        // Plenty of tools rewrite a file byte-for-byte, or touch mtime without writing
        // at all. Prompting for those would train the user to dismiss the prompt.
        if (contentHash.AsSpan().SequenceEqual(hash))
        {
            return;
        }

        IsStale = true;
        ChangedOnDisk?.Invoke(this, EventArgs.Empty);
    }

    private bool TryRead(out string text, out byte[] hash)
    {
        text = string.Empty;
        hash = [];

        try
        {
            using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);

            var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
            hash = SHA256.HashData(bytes);
            text = Decode(bytes);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Honours a byte order mark when there is one and assumes UTF-8 otherwise, which is
    /// what markdown is in practice. Undecodable bytes become replacement characters
    /// rather than throwing — a partly mangled document still beats an error page.
    /// </summary>
    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(Encoding.UTF8.Preamble))
        {
            return Encoding.UTF8.GetString(bytes[Encoding.UTF8.Preamble.Length..]);
        }

        if (bytes.Length >= 2)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes[2..]);
            }

            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes[2..]);
            }
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private static string RenderError(string message) =>
        $"<p style=\"color:var(--fg-muted)\">{WebUtility.HtmlEncode(message)}</p>";

    public void Dispose()
    {
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
        debounce.Dispose();
    }
}
