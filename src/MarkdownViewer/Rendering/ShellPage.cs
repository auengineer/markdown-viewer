using System.Security.Cryptography;

namespace MarkdownViewer.Rendering;

/// <summary>
/// The host page, loaded once per window. Documents arrive as HTML fragments over the
/// message channel and are swapped into <c>#doc</c>; this page itself never navigates.
/// </summary>
internal static class ShellPage
{
    private static readonly string Css = EmbeddedAssets.Read("viewer.css");
    private static readonly string Syntax = EmbeddedAssets.Read("syntax.js");
    private static readonly string Viewer = EmbeddedAssets.Read("viewer.js");

    /// <param name="dark">Baked into the markup so the page never flashes the wrong theme.</param>
    public static string Build(bool dark)
    {
        // Markdown may legitimately contain raw HTML, which means it may contain script
        // tags. A nonce lets our two scripts run while blocking anything the document
        // brings with it, and default-src 'none' keeps a document from reaching the
        // network at all except for images.
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

        return $"""
            <!doctype html>
            <html lang="en" data-theme="{(dark ? "dark" : "light")}">
            <head>
            <meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="
              default-src 'none';
              img-src {LocalAssets.Origin} https: data: blob:;
              media-src {LocalAssets.Origin} https: data:;
              style-src 'nonce-{nonce}';
              style-src-attr 'unsafe-inline';
              script-src 'nonce-{nonce}';
              font-src data:;
              base-uri 'none';
              form-action 'none';
              frame-src 'none';
              object-src 'none';">
            <title>Markdown Viewer</title>
            <style nonce="{nonce}">
            {Css}
            </style>
            </head>
            <body>
            <div id="doc"></div>
            <script nonce="{nonce}">
            {Syntax}
            </script>
            <script nonce="{nonce}">
            {Viewer}
            </script>
            </body>
            </html>
            """;
    }
}
