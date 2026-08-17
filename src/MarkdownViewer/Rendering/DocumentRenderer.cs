using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownViewer.Rendering;

/// <summary>A heading, for the outline pane.</summary>
internal sealed record OutlineEntry(int Level, string Text, string Anchor);

internal sealed record RenderedDocument(string Html, IReadOnlyList<OutlineEntry> Outline);

internal static class DocumentRenderer
{
    /// <summary>
    /// Built once and shared: constructing a pipeline is the expensive part of Markdig,
    /// parsing is not.
    ///
    /// Extensions are listed explicitly rather than using UseAdvancedExtensions, which
    /// also enables citations, custom containers and mathematics. Those reinterpret
    /// ordinary characters like <c>$</c> and <c>""</c>, so documents written for GitHub
    /// would render differently here for no benefit.
    ///
    /// EmphasisExtras is restricted to strikethrough for the same reason. Its other
    /// options claim <c>^</c> and <c>~</c> for superscript and subscript, which turns a
    /// single-tilde <c>~word~</c> into subscript where GitHub means strikethrough, and
    /// swallows carets inside LaTeX such as <c>$$\int_0^1 x^2$$</c> into a superscript
    /// span instead of leaving them verbatim.
    ///
    /// This option covers <c>~~double~~</c> only, so <c>~single~</c> renders as literal
    /// text. Markdig has no single-tilde strikethrough; showing the tildes is a benign
    /// fallback where subscript was an actively wrong reading.
    /// </summary>
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseGridTables()
        .UseTaskLists()
        .UseAutoLinks()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
        .UseFootnotes()
        .UseDefinitionLists()
        .UseListExtras()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UseYamlFrontMatter()
        .Build();

    public static RenderedDocument Render(string markdown, string documentDirectory)
    {
        var document = Markdown.Parse(markdown, Pipeline);

        RewriteLocalImages(document, documentDirectory);
        var outline = BuildOutline(document);

        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.Render(document);
        writer.Flush();

        return new RenderedDocument(writer.ToString(), outline);
    }

    /// <summary>
    /// Points relative image URLs at the synthetic origin the host serves.
    /// Images written as raw HTML are left alone — rewriting arbitrary HTML attributes
    /// reliably is not worth the failure modes, and markdown image syntax covers the
    /// overwhelming majority of documents.
    /// </summary>
    private static void RewriteLocalImages(MarkdownDocument document, string documentDirectory)
    {
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (!link.IsImage || link.Url is null)
            {
                continue;
            }

            if (LocalAssets.TryResolve(link.Url, documentDirectory, out var absolute))
            {
                link.Url = LocalAssets.ToRequestUri(absolute);
            }
        }
    }

    private static List<OutlineEntry> BuildOutline(MarkdownDocument document)
    {
        var entries = new List<OutlineEntry>();

        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            // AutoIdentifiers assigns the anchor; without one there is nothing to link to.
            if (heading.GetAttributes().Id is not { Length: > 0 } anchor)
            {
                continue;
            }

            var text = FlattenText(heading.Inline);
            if (text.Length > 0)
            {
                entries.Add(new OutlineEntry(heading.Level, text, anchor));
            }
        }

        return entries;
    }

    /// <summary>Plain text of a heading, ignoring emphasis, links and other markup.</summary>
    private static string FlattenText(ContainerInline? container)
    {
        if (container is null)
        {
            return string.Empty;
        }

        var text = new System.Text.StringBuilder();
        Append(container, text);
        return text.ToString().Trim();

        static void Append(ContainerInline container, System.Text.StringBuilder text)
        {
            foreach (var inline in container)
            {
                switch (inline)
                {
                    case LiteralInline literal:
                        text.Append(literal.Content.AsSpan());
                        break;
                    case CodeInline code:
                        text.Append(code.Content);
                        break;
                    case LineBreakInline:
                        text.Append(' ');
                        break;
                    case ContainerInline nested:
                        Append(nested, text);
                        break;
                }
            }
        }
    }
}
