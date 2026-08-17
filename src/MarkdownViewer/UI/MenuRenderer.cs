namespace MarkdownViewer.UI;

/// <summary>
/// Themes the menu bar and its drop-downs.
///
/// WinForms menus paint from a fixed colour table that ignores the OS theme, so a dark
/// window would otherwise carry a white menu.
/// </summary>
internal sealed class MenuRenderer(ThemePalette palette)
    : ToolStripProfessionalRenderer(new MenuColorTable(palette))
{
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item?.Enabled == false ? palette.MutedText : palette.Text;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = palette.Text;
        base.OnRenderArrow(e);
    }
}

internal sealed class MenuColorTable(ThemePalette palette) : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => palette.Surface;

    public override Color MenuStripGradientBegin => palette.Window;

    public override Color MenuStripGradientEnd => palette.Window;

    public override Color MenuItemSelected => palette.Selection;

    public override Color MenuItemSelectedGradientBegin => palette.Selection;

    public override Color MenuItemSelectedGradientEnd => palette.Selection;

    public override Color MenuItemPressedGradientBegin => palette.Hover;

    public override Color MenuItemPressedGradientMiddle => palette.Hover;

    public override Color MenuItemPressedGradientEnd => palette.Hover;

    public override Color MenuItemBorder => palette.Border;

    public override Color MenuBorder => palette.Border;

    public override Color ImageMarginGradientBegin => palette.Surface;

    public override Color ImageMarginGradientMiddle => palette.Surface;

    public override Color ImageMarginGradientEnd => palette.Surface;

    public override Color SeparatorDark => palette.Border;

    public override Color SeparatorLight => palette.Border;
}
