using System.Reflection;

namespace MarkdownViewer.Rendering;

/// <summary>Reads the CSS/JS compiled into the executable.</summary>
internal static class EmbeddedAssets
{
    private const string Prefix = "MarkdownViewer.Rendering.Assets.";

    private static readonly Assembly Assembly = typeof(EmbeddedAssets).Assembly;

    public static string Read(string fileName)
    {
        using var stream = Assembly.GetManifestResourceStream(Prefix + fileName)
            ?? throw new InvalidOperationException($"Embedded asset '{fileName}' is missing from the build.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
