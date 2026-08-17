using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace MarkdownViewer.UI;

/// <summary>
/// The tab bar.
///
/// Owner-drawn rather than a TabControl because it has to theme itself to the OS,
/// show per-tab state, and — the part no stock control offers — recognise a drag that
/// leaves the strip as a request to tear the document into its own window.
/// </summary>
internal sealed class TabStrip : Control
{
    private const int LogicalHeight = 34;
    private const int LogicalMinWidth = 92;
    private const int LogicalMaxWidth = 220;
    private const int LogicalPadding = 10;
    private const int LogicalCloseSize = 16;

    private readonly List<TabInfo> tabs = [];
    private readonly ToolTip toolTip = new() { InitialDelay = 700, ReshowDelay = 400 };

    private ThemePalette palette = ThemePalette.Light;
    private int selectedIndex = -1;
    private int hoverIndex = -1;
    private bool hoverClose;
    private int scrollOffset;

    private int dragIndex = -1;
    private Point dragOrigin;
    private bool dragging;
    private string? tooltipFor;
    private Font? badgeFont;

    private static readonly Color FavoriteColor = Color.FromArgb(0xE3, 0xA0, 0x08);

    /// <summary>Cached: the star is drawn on every repaint of every tab.</summary>
    private Font BadgeFont => badgeFont ??= new Font(Font.FontFamily, Font.Size * 0.85f);

    public TabStrip()
    {
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AllowDrop = true;
        TabStop = false;
        Height = LogicalToDeviceUnits(LogicalHeight);
    }

    public event EventHandler? SelectedIndexChanged;
    public event EventHandler<int>? CloseRequested;
    public event EventHandler<TearOffEventArgs>? TearOffRequested;
    public event EventHandler<string[]>? FilesDropped;

    public IReadOnlyList<TabInfo> Tabs => tabs;

    public int Count => tabs.Count;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            var clamped = tabs.Count == 0 ? -1 : Math.Clamp(value, 0, tabs.Count - 1);
            if (clamped == selectedIndex)
            {
                return;
            }

            selectedIndex = clamped;
            EnsureVisible(clamped);
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public TabInfo? Selected => selectedIndex >= 0 ? tabs[selectedIndex] : null;

    public void AddTab(TabInfo tab)
    {
        tabs.Add(tab);
        LayoutTabs();
        SelectedIndex = tabs.Count - 1;
        Invalidate();
    }

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= tabs.Count)
        {
            return;
        }

        tabs.RemoveAt(index);

        // Keep the neighbour selected, the way every tabbed editor behaves.
        if (tabs.Count == 0)
        {
            selectedIndex = -1;
        }
        else if (selectedIndex >= tabs.Count)
        {
            selectedIndex = tabs.Count - 1;
        }
        else if (index < selectedIndex)
        {
            selectedIndex--;
        }

        LayoutTabs();
        Invalidate();
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    public int IndexOf(Func<TabInfo, bool> predicate) => tabs.FindIndex(new Predicate<TabInfo>(predicate));

    public void ApplyPalette(ThemePalette value)
    {
        palette = value;
        BackColor = value.Surface;
        Invalidate();
    }

    /// <summary>Repaints after a caller mutates tab state such as <see cref="TabInfo.Stale"/>.</summary>
    public void Refresh(int index)
    {
        if (index >= 0 && index < tabs.Count)
        {
            LayoutTabs();
            Invalidate();
        }
    }

    // ---- layout -------------------------------------------------------------

    private void LayoutTabs()
    {
        if (tabs.Count == 0)
        {
            scrollOffset = 0;
            return;
        }

        var min = LogicalToDeviceUnits(LogicalMinWidth);
        var max = LogicalToDeviceUnits(LogicalMaxWidth);
        var pad = LogicalToDeviceUnits(LogicalPadding);
        var close = LogicalToDeviceUnits(LogicalCloseSize);

        using var graphics = CreateGraphics();
        var widths = new int[tabs.Count];
        var total = 0;

        for (var i = 0; i < tabs.Count; i++)
        {
            var text = TextRenderer.MeasureText(graphics, tabs[i].Text, Font).Width;
            var badges = (tabs[i].Favorite ? close : 0) + (tabs[i].Stale ? close / 2 : 0);
            widths[i] = Math.Clamp(text + badges + close + (pad * 3), min, max);
            total += widths[i];
        }

        // Too many tabs to fit: shrink them evenly, then let the wheel scroll the rest.
        if (total > Width && tabs.Count > 0)
        {
            var even = Math.Max(min, Width / tabs.Count);
            for (var i = 0; i < widths.Length; i++)
            {
                widths[i] = even;
            }

            total = even * tabs.Count;
        }

        scrollOffset = Math.Clamp(scrollOffset, 0, Math.Max(0, total - Width));

        var x = -scrollOffset;
        for (var i = 0; i < tabs.Count; i++)
        {
            tabs[i].Bounds = new Rectangle(x, 0, widths[i], Height);
            tabs[i].CloseBounds = new Rectangle(
                x + widths[i] - close - pad, (Height - close) / 2, close, close);
            x += widths[i];
        }
    }

    private void EnsureVisible(int index)
    {
        if (index < 0 || index >= tabs.Count)
        {
            return;
        }

        LayoutTabs();
        var bounds = tabs[index].Bounds;
        if (bounds.Left < 0)
        {
            scrollOffset += bounds.Left;
        }
        else if (bounds.Right > Width)
        {
            scrollOffset += bounds.Right - Width;
        }

        LayoutTabs();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutTabs();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        badgeFont?.Dispose();
        badgeFont = null;
        LayoutTabs();
    }

    // ---- painting -----------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(palette.Surface);

        for (var i = 0; i < tabs.Count; i++)
        {
            if (tabs[i].Bounds.Right > 0 && tabs[i].Bounds.Left < Width)
            {
                PaintTab(g, i);
            }
        }

        using var edge = new Pen(palette.Border);
        g.DrawLine(edge, 0, Height - 1, Width, Height - 1);
    }

    private void PaintTab(Graphics g, int index)
    {
        var tab = tabs[index];
        var bounds = tab.Bounds;
        var active = index == selectedIndex;
        var pad = LogicalToDeviceUnits(LogicalPadding);

        var background = active ? palette.Window : index == hoverIndex ? palette.Hover : palette.Surface;
        using (var brush = new SolidBrush(background))
        {
            g.FillRectangle(brush, bounds);
        }

        // The active tab reads as continuous with the document below it: an accent line
        // on top, and no separator underneath.
        if (active)
        {
            using var accent = new SolidBrush(palette.Accent);
            g.FillRectangle(accent, bounds.X, 0, bounds.Width, LogicalToDeviceUnits(2));
        }
        else
        {
            using var edge = new Pen(palette.Border);
            g.DrawLine(edge, bounds.Right - 1, pad / 2, bounds.Right - 1, Height - pad / 2);
        }

        var textLeft = bounds.X + pad;

        if (tab.Favorite)
        {
            var size = LogicalToDeviceUnits(LogicalCloseSize);
            TextRenderer.DrawText(g, "★", BadgeFont, new Rectangle(textLeft, 0, size, Height),
                FavoriteColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            textLeft += size;
        }

        if (tab.Stale)
        {
            using var dot = new SolidBrush(palette.Accent);
            var size = LogicalToDeviceUnits(7);
            g.FillEllipse(dot, textLeft, (Height - size) / 2, size, size);
            textLeft += size + (pad / 2);
        }

        var textBounds = Rectangle.FromLTRB(textLeft, 0, tab.CloseBounds.Left - (pad / 2), Height);
        TextRenderer.DrawText(g, tab.Text, Font, textBounds,
            active ? palette.Text : palette.MutedText,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);

        PaintCloseButton(g, tab.CloseBounds, active || index == hoverIndex,
            hoverClose && index == hoverIndex);
    }

    private void PaintCloseButton(Graphics g, Rectangle bounds, bool visible, bool hot)
    {
        if (!visible)
        {
            return;
        }

        if (hot)
        {
            using var background = new SolidBrush(palette.Selection);
            g.FillEllipse(background, bounds);
        }

        var inset = bounds.Width / 3;
        using var pen = new Pen(hot ? palette.Text : palette.MutedText, LogicalToDeviceUnits(1) + 0.2f);
        g.DrawLine(pen, bounds.Left + inset, bounds.Top + inset, bounds.Right - inset, bounds.Bottom - inset);
        g.DrawLine(pen, bounds.Right - inset, bounds.Top + inset, bounds.Left + inset, bounds.Bottom - inset);
    }

    // ---- mouse --------------------------------------------------------------

    private int HitTest(Point point) => tabs.FindIndex(tab => tab.Bounds.Contains(point));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (dragIndex >= 0 && e.Button == MouseButtons.Left)
        {
            UpdateDrag(e);
            return;
        }

        var index = HitTest(e.Location);
        var overClose = index >= 0 && tabs[index].CloseBounds.Contains(e.Location);

        if (index != hoverIndex || overClose != hoverClose)
        {
            hoverIndex = index;
            hoverClose = overClose;
            Invalidate();
        }

        var path = index >= 0 ? tabs[index].ToolTip : null;
        if (path != tooltipFor)
        {
            tooltipFor = path;
            toolTip.SetToolTip(this, path ?? string.Empty);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverIndex != -1)
        {
            hoverIndex = -1;
            hoverClose = false;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var index = HitTest(e.Location);
        if (index < 0)
        {
            return;
        }

        if (e.Button == MouseButtons.Left && tabs[index].CloseBounds.Contains(e.Location))
        {
            CloseRequested?.Invoke(this, index);
            return;
        }

        // Middle click closes, matching browsers and Notepad++.
        if (e.Button == MouseButtons.Middle)
        {
            CloseRequested?.Invoke(this, index);
            return;
        }

        SelectedIndex = index;

        if (e.Button == MouseButtons.Left)
        {
            dragIndex = index;
            dragOrigin = e.Location;
            dragging = false;
            Capture = true;
        }
    }

    private void UpdateDrag(MouseEventArgs e)
    {
        if (!dragging)
        {
            var drag = SystemInformation.DragSize;
            if (Math.Abs(e.X - dragOrigin.X) < drag.Width && Math.Abs(e.Y - dragOrigin.Y) < drag.Height)
            {
                return;
            }

            dragging = true;
        }

        // Dragging clear of the strip means "give this document its own window".
        var escapeDistance = Height;
        if (e.Y < -escapeDistance || e.Y > Height + escapeDistance)
        {
            var index = dragIndex;
            EndDrag();
            TearOffRequested?.Invoke(this, new TearOffEventArgs(index, PointToScreen(e.Location)));
            return;
        }

        var target = HitTest(e.Location);
        if (target >= 0 && target != dragIndex)
        {
            (tabs[dragIndex], tabs[target]) = (tabs[target], tabs[dragIndex]);
            selectedIndex = target;
            dragIndex = target;
            LayoutTabs();
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        EndDrag();
    }

    private void EndDrag()
    {
        dragIndex = -1;
        dragging = false;
        Capture = false;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        scrollOffset -= e.Delta;
        LayoutTabs();
        Invalidate();
    }

    // ---- drop target --------------------------------------------------------

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Effect = HasFiles(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effect = HasFiles(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
        {
            FilesDropped?.Invoke(this, files);
        }
    }

    private static bool HasFiles(IDataObject? data) => data?.GetDataPresent(DataFormats.FileDrop) == true;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            toolTip.Dispose();
            badgeFont?.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal sealed class TabInfo(string text, string toolTip, object tag)
{
    public string Text { get; set; } = text;

    public string ToolTip { get; set; } = toolTip;

    public object Tag { get; } = tag;

    public bool Stale { get; set; }

    public bool Favorite { get; set; }

    internal Rectangle Bounds { get; set; }

    internal Rectangle CloseBounds { get; set; }
}

internal sealed class TearOffEventArgs(int index, Point screenLocation) : EventArgs
{
    public int Index { get; } = index;

    public Point ScreenLocation { get; } = screenLocation;
}
