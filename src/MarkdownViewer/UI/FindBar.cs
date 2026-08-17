namespace MarkdownViewer.UI;

/// <summary>Ctrl+F search strip. Queries run in the page; this only collects input.</summary>
internal sealed class FindBar : Panel
{
    private readonly TextBox query = new() { BorderStyle = BorderStyle.FixedSingle };
    private readonly Label status = new() { TextAlign = ContentAlignment.MiddleRight, AutoSize = false };
    private readonly ToolTip tips = new();
    private readonly Button previous = MakeButton("↑");
    private readonly Button next = MakeButton("↓");
    private readonly Button close = MakeButton("✕");

    public FindBar()
    {
        tips.SetToolTip(previous, "Previous match (Shift+F3)");
        tips.SetToolTip(next, "Next match (F3)");
        tips.SetToolTip(close, "Close (Esc)");

        Height = LogicalToDeviceUnits(34);
        Visible = false;
        Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(4), LogicalToDeviceUnits(8), LogicalToDeviceUnits(4));

        query.TextChanged += (_, _) => QueryChanged?.Invoke(this, query.Text);
        query.KeyDown += OnQueryKeyDown;

        previous.Click += (_, _) => Step?.Invoke(this, -1);
        next.Click += (_, _) => Step?.Invoke(this, 1);
        close.Click += (_, _) => Hide();

        Controls.AddRange([query, status, previous, next, close]);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        LayoutChildren();
    }

    /// <summary>
    /// Positioned explicitly; see NotificationBar. The text box matters here — its height
    /// is font-driven and cannot be stretched, so docking would leave it top-aligned.
    /// </summary>
    private void LayoutChildren()
    {
        var area = DisplayRectangle;
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        var gap = LogicalToDeviceUnits(6);
        var size = LogicalToDeviceUnits(26);
        var top = area.Top + ((area.Height - size) / 2);

        var right = area.Right;
        foreach (var button in new[] { close, next, previous })
        {
            right -= size;
            button.SetBounds(right, top, size, size);
            right -= gap;
        }

        // The text box height is font-driven, so it is centred rather than stretched.
        var available = Math.Max(0, right - area.Left - LogicalToDeviceUnits(96));
        var width = Math.Min(LogicalToDeviceUnits(260), available);
        query.SetBounds(area.Left, area.Top + ((area.Height - query.Height) / 2), width, query.Height);

        var statusLeft = query.Right + gap;
        status.SetBounds(statusLeft, area.Top, Math.Max(0, right - statusLeft), area.Height);
    }

    public event EventHandler<string>? QueryChanged;
    public event EventHandler<int>? Step;
    public event EventHandler? Dismissed;

    public void Open()
    {
        Visible = true;
        LayoutChildren();
        query.SelectAll();
        query.Focus();
        if (query.TextLength > 0)
        {
            QueryChanged?.Invoke(this, query.Text);
        }
    }

    public new void Hide()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        Dismissed?.Invoke(this, EventArgs.Empty);
    }

    public void SetResult(int count, int index) =>
        status.Text = query.TextLength == 0 ? string.Empty
            : count == 0 ? "No results"
            : $"{index} of {count}";

    public void ApplyPalette(ThemePalette palette)
    {
        BackColor = palette.Surface;
        query.BackColor = palette.Window;
        query.ForeColor = palette.Text;
        status.BackColor = palette.Surface;
        status.ForeColor = palette.MutedText;

        foreach (var button in new[] { previous, next, close })
        {
            button.BackColor = palette.Surface;
            button.ForeColor = palette.Text;
            button.FlatAppearance.MouseOverBackColor = palette.Hover;
            button.FlatAppearance.MouseDownBackColor = palette.Selection;
        }
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:
                Step?.Invoke(this, e.Shift ? -1 : 1);
                break;
            case Keys.Escape:
                Hide();
                break;
            default:
                return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private static Button MakeButton(string text)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            TabStop = false,
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tips.Dispose();
        }

        base.Dispose(disposing);
    }
}
