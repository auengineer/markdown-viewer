namespace MarkdownViewer.Rendering;

/// <summary>
/// Maps images referenced relatively in a document onto a synthetic origin the host
/// serves from disk.
///
/// The shell page cannot be a <c>file://</c> document — that origin is too restricted
/// to be useful — so relative image paths would otherwise never resolve. Rewriting them
/// onto one synthetic host keeps every tab working regardless of which folder its
/// document lives in, with no per-switch remapping.
/// </summary>
internal static class LocalAssets
{
    public const string Origin = "https://mdv.localhost";
    public const string ShellUrl = Origin + "/";
    public const string RequestFilter = Origin + "/*";

    private const string AssetPath = "/asset";

    public static string ToRequestUri(string absolutePath) =>
        $"{Origin}{AssetPath}?p={Uri.EscapeDataString(absolutePath)}";

    /// <summary>Resolves a document-relative URL to a full path, or fails for anything remote.</summary>
    public static bool TryResolve(string url, string documentDirectory, out string absolutePath)
    {
        absolutePath = string.Empty;

        if (string.IsNullOrWhiteSpace(url) || url.StartsWith('#'))
        {
            return false;
        }

        // Anything carrying a scheme (http, https, data, mailto, file) is left alone.
        if (Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            return false;
        }

        // Markdown authors write URL-encoded paths for names containing spaces, and may
        // append a fragment or query that is meaningless on disk.
        var path = url.Split('#', '?')[0];
        if (path.Length == 0)
        {
            return false;
        }

        try
        {
            path = Uri.UnescapeDataString(path).Replace('/', Path.DirectorySeparatorChar);
            absolutePath = Path.GetFullPath(Path.Combine(documentDirectory, path));
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Extracts the file path from a request URI produced by <see cref="ToRequestUri"/>.</summary>
    public static bool TryReadRequest(Uri uri, out string absolutePath)
    {
        absolutePath = string.Empty;
        if (!uri.AbsolutePath.Equals(AssetPath, StringComparison.Ordinal))
        {
            return false;
        }

        var query = uri.Query;
        const string Key = "?p=";
        if (!query.StartsWith(Key, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            absolutePath = Uri.UnescapeDataString(query[Key.Length..]);
            return absolutePath.Length > 0;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
