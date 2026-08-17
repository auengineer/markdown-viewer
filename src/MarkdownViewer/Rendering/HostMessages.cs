using System.Text.Json.Serialization;

namespace MarkdownViewer.Rendering;

// Messages the host posts into the page. Each carries the discriminator the page
// switches on. Replies from the page are read with JsonDocument instead, which avoids
// needing a polymorphic converter for four small shapes.

internal sealed record RenderMessage(string Html, double Scroll)
{
    public string Type => "render";
}

internal sealed record ThemeMessage(string Theme)
{
    public string Type => "theme";
}

internal sealed record ScrollToMessage(string Anchor)
{
    public string Type => "scrollTo";
}

internal sealed record FindMessage(string Query, bool CaseSensitive)
{
    public string Type => "find";
}

internal sealed record FindStepMessage(int Delta)
{
    public string Type => "findStep";
}

internal sealed record CommandMessage(string Type);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RenderMessage))]
[JsonSerializable(typeof(ThemeMessage))]
[JsonSerializable(typeof(ScrollToMessage))]
[JsonSerializable(typeof(FindMessage))]
[JsonSerializable(typeof(FindStepMessage))]
[JsonSerializable(typeof(CommandMessage))]
internal sealed partial class MessageJson : JsonSerializerContext;
