namespace MarkdownViewer.UI;

/// <summary>
/// An inline prompt above the document.
///
/// Used instead of a modal dialog for the file-changed notice: the change arrives while
/// the user is working in another application, and a dialog that steals focus at that
/// moment interrupts whatever they were actually doing.
/// </summary>
internal sealed class NotificationBar : Panel
{
    private readonly Label message = new() { TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button primary = MakeButton();
    private readonly Button secondary = MakeButton();

    public NotificationBar()
    {
        Height = LogicalToDeviceUnits(36);
        Visible = false;
        Padding = new Padding(LogicalToDeviceUnits(12), 0, LogicalToDeviceUnits(8), 0);

        primary.Click += (_, _) => PrimaryClicked?.Invoke(this, EventArgs.Empty);
        secondary.Click += (_, _) => Dismiss();

        Controls.AddRange([message, secondary, primary]);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        LayoutChildren();
    }

    /// <summary>
    /// Positioned explicitly rather than by docking, which cannot vertically centre
    /// fixed-height buttons in a taller bar or space them evenly. Also called from
    /// <see cref="Post"/> so the bar is correct on the frame it first appears.
    /// </summary>
    private void LayoutChildren()
    {
        var area = DisplayRectangle;
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        var gap = LogicalToDeviceUnits(6);
        var width = LogicalToDeviceUnits(84);
        var height = Math.Min(area.Height, LogicalToDeviceUnits(26));
        var top = area.Top + ((area.Height - height) / 2);

        var right = area.Right;
        foreach (var button in new[] { primary, secondary })
        {
            right -= width;
            button.SetBounds(right, top, width, height);
            right -= gap;
        }

        message.SetBounds(area.Left, area.Top, Math.Max(0, right - area.Left - gap), area.Height);
    }

    public event EventHandler? PrimaryClicked;

    public void Post(string text, string primaryText, string secondaryText)
    {
        message.Text = text;
        primary.Text = primaryText;
        secondary.Text = secondaryText;
        Visible = true;
        LayoutChildren();
    }

    public void Dismiss() => Visible = false;

    public void ApplyPalette(ThemePalette palette)
    {
        BackColor = palette.Hover;
        message.ForeColor = palette.Text;

        foreach (var button in new[] { primary, secondary })
        {
            button.BackColor = palette.Surface;
            button.ForeColor = palette.Text;
            button.FlatAppearance.BorderColor = palette.Border;
            button.FlatAppearance.MouseOverBackColor = palette.Selection;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(BackColor);
        e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }

    private static Button MakeButton()
    {
        var button = new Button { FlatStyle = FlatStyle.Flat, TabStop = false };
        button.FlatAppearance.BorderSize = 1;
        return button;
    }
}
