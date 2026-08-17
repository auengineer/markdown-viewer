using MarkdownViewer.Rendering;

namespace MarkdownViewer.UI;

/// <summary>
/// The heading list.
///
/// A flat, indented list rather than a TreeView: headings already carry their depth,
/// nobody wants to expand nodes to find a section, and an owner-drawn ListBox themes
/// cleanly where a TreeView does not.
/// </summary>
internal sealed class OutlinePane : ListBox
{
    private const int LogicalIndent = 12;

    private ThemePalette palette = ThemePalette.Light;

    public OutlinePane()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        // Never the initial focus: the document should own the keyboard.
        TabStop = false;
        ItemHeight = LogicalToDeviceUnits(22);
    }

    public event EventHandler<string>? AnchorSelected;

    public void SetOutline(IReadOnlyList<OutlineEntry> entries)
    {
        BeginUpdate();
        Items.Clear();
        foreach (var entry in entries)
        {
            Items.Add(entry);
        }

        EndUpdate();
    }

    public void ApplyPalette(ThemePalette value)
    {
        palette = value;
        BackColor = value.Surface;
        ForeColor = value.Text;
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
        {
            return;
        }

        var entry = (OutlineEntry)Items[e.Index]!;
        var selected = (e.State & DrawItemState.Selected) != 0;

        using (var background = new SolidBrush(selected ? palette.Selection : palette.Surface))
        {
            e.Graphics.FillRectangle(background, e.Bounds);
        }

        // Top-level headings carry the structure; deeper ones are supporting detail.
        var colour = selected || entry.Level <= 2 ? palette.Text : palette.MutedText;
        var indent = LogicalToDeviceUnits(LogicalIndent) * (entry.Level - 1);
        var bounds = new Rectangle(
            e.Bounds.X + indent + LogicalToDeviceUnits(8), e.Bounds.Y,
            e.Bounds.Width - indent - LogicalToDeviceUnits(12), e.Bounds.Height);

        TextRenderer.DrawText(e.Graphics, entry.Text, Font, bounds, colour,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);

        // Click rather than SelectedIndexChanged, so clicking the current heading jumps
        // back to it instead of doing nothing.
        var index = IndexFromPoint(e.Location);
        if (index >= 0 && index < Items.Count)
        {
            AnchorSelected?.Invoke(this, ((OutlineEntry)Items[index]!).Anchor);
        }
    }
}
