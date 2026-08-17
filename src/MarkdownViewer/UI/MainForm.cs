using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using MarkdownViewer.App;
using MarkdownViewer.Documents;
using MarkdownViewer.Interop;
using MarkdownViewer.Rendering;
using Microsoft.Web.WebView2.Core;

namespace MarkdownViewer.UI;

/// <summary>One window: a tab strip, an outline, and a shared rendering surface.</summary>
internal sealed class MainForm : Form
{
    private static readonly string[] MarkdownExtensions =
        [".md", ".markdown", ".mdown", ".mkd", ".mdx", ".text", ".txt"];

    private const string EmptyStateHtml =
        """<p style="color:var(--fg-muted);text-align:center;margin-top:20vh">""" +
        "No document open.<br>Press <b>Ctrl+O</b> to open a file, or drop one onto this window.</p>";

    private readonly StartupOptions options;
    private readonly List<MarkdownFile> files = [];

    private readonly MenuStrip menu = new();
    private readonly TabStrip tabs = new() { Dock = DockStyle.Top };
    private readonly NotificationBar notice = new() { Dock = DockStyle.Top };
    private readonly SplitContainer split = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
    private readonly OutlinePane outline = new() { Dock = DockStyle.Fill };
    private readonly FindBar findBar = new() { Dock = DockStyle.Top };
    private readonly DocumentView view;
    private readonly InstanceServer instanceServer;

    private readonly ToolStripMenuItem recentMenu = new("Open &Recent");
    private readonly ToolStripMenuItem favoritesMenu = new("F&avorites");
    private readonly ToolStripMenuItem favoriteToggle = new("Add to &Favorites") { ShortcutKeys = Keys.Control | Keys.D };
    private readonly ToolStripMenuItem outlineToggle = new("&Outline") { CheckOnClick = true };
    private readonly ToolStripMenuItem autoReloadToggle = new("Reload Changed Files &Automatically") { CheckOnClick = true };

    private AppState state = AppStateStore.Load();
    private ThemePalette palette = ThemePalette.Light;
    private bool dark;

    public MainForm(StartupOptions options)
    {
        this.options = options;
        view = new DocumentView(IsAssetAllowed) { Dock = DockStyle.Fill };

        // Control implements ISynchronizeInvoke, so requests arriving on the listener's
        // thread are marshalled onto the UI thread for us.
        instanceServer = new InstanceServer(this);
        instanceServer.OpenRequested += OnOpenRequestedByAnotherLaunch;

        Text = "Markdown Viewer";
        Icon = LoadWindowIcon();
        MinimumSize = new Size(480, 320);
        AllowDrop = true;
        KeyPreview = true;

        BuildMenu();
        BuildLayout();
        WireEvents();
        ApplyStartupBounds();

        dark = ThemePalette.IsSystemDark();
        ApplyTheme();
    }

    private MarkdownFile? CurrentFile => tabs.Selected?.Tag as MarkdownFile;

    /// <summary>
    /// ApplicationIcon covers Explorer and the taskbar, but a window's title bar and
    /// Alt+Tab entry come from Form.Icon, which WinForms does not populate from the
    /// executable. Loading the multi-size .ico lets Windows pick the right resolution
    /// for each of those.
    /// </summary>
    private static Icon? LoadWindowIcon()
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("MarkdownViewer.app.ico");
        return stream is null ? null : new Icon(stream);
    }

    // ---- construction -------------------------------------------------------

    private void BuildMenu()
    {
        var fileMenu = new ToolStripMenuItem("&File");
        fileMenu.DropDownItems.AddRange(
        [
            Item("&Open…", Keys.Control | Keys.O, PromptForFile),
            recentMenu,
            favoritesMenu,
            new ToolStripSeparator(),
            Item("&Close Tab", Keys.Control | Keys.W, () => CloseTab(tabs.SelectedIndex)),
            new ToolStripSeparator(),
            Item("E&xit", Keys.None, Close),
        ]);
        fileMenu.DropDownOpening += (_, _) => RefreshFileMenu();

        var documentMenu = new ToolStripMenuItem("&Document");
        documentMenu.DropDownItems.AddRange(
        [
            Item("&Edit", Keys.Control | Keys.E, EditCurrent),
            Item("&Reload", Keys.F5, () => ReloadFile(CurrentFile)),
            favoriteToggle,
            new ToolStripSeparator(),
            Item("Open in &New Window", Keys.None, () => DetachTab(tabs.SelectedIndex, null)),
            Item("Open Containing &Folder", Keys.None, RevealCurrent),
            new ToolStripSeparator(),
            Item("Choose E&ditor…", Keys.None, ChooseEditor),
        ]);
        documentMenu.DropDownOpening += (_, _) => RefreshDocumentMenu();

        var viewMenu = new ToolStripMenuItem("&View");
        viewMenu.DropDownItems.AddRange(
        [
            outlineToggle,
            Item("&Find…", Keys.Control | Keys.F, findBar.Open),
            new ToolStripSeparator(),
            autoReloadToggle,
        ]);

        favoriteToggle.Click += (_, _) => ToggleFavorite();
        outlineToggle.Checked = state.Preferences.ShowOutline;
        outlineToggle.CheckedChanged += (_, _) => SetOutlineVisible(outlineToggle.Checked);
        autoReloadToggle.Checked = state.Preferences.AutoReload;
        autoReloadToggle.CheckedChanged += (_, _) =>
        {
            state.Preferences.AutoReload = autoReloadToggle.Checked;
            AppStateStore.Update(s => s.Preferences.AutoReload = autoReloadToggle.Checked);
        };

        menu.Items.AddRange([fileMenu, documentMenu, viewMenu]);
        menu.Dock = DockStyle.Top;
    }

    private void BuildLayout()
    {
        split.Panel1.Controls.Add(outline);
        split.Panel2.Controls.Add(view);
        split.Panel2.Controls.Add(findBar);

        // Docking is applied from the end of the collection backwards, so the fill
        // control goes in first and the top-most strip goes in last.
        Controls.Add(split);
        Controls.Add(notice);
        Controls.Add(tabs);
        Controls.Add(menu);

        MainMenuStrip = menu;
        SetOutlineVisible(state.Preferences.ShowOutline);
    }

    private void WireEvents()
    {
        tabs.SelectedIndexChanged += (_, _) => ShowCurrent();
        tabs.CloseRequested += (_, index) => CloseTab(index);
        tabs.TearOffRequested += (_, e) => DetachTab(e.Index, e.ScreenLocation);
        tabs.FilesDropped += (_, paths) => OpenAll(paths);

        outline.AnchorSelected += (_, anchor) => view.ScrollToAnchor(anchor);

        findBar.QueryChanged += (_, query) => view.Find(query, caseSensitive: false);
        findBar.Step += (_, delta) => view.StepFind(delta);
        findBar.Dismissed += (_, _) =>
        {
            view.ClearFind();
            view.Focus();
        };

        notice.PrimaryClicked += (_, _) => ReloadFile(CurrentFile);

        view.ScrollChanged += (_, value) =>
        {
            if (CurrentFile is { } file)
            {
                file.Scroll = value;
            }
        };
        view.LinkActivated += (_, href) => FollowLink(href);
        view.FindResultChanged += (_, e) => findBar.SetResult(e.Count, e.Index);
        view.AcceleratorPressed += (_, e) => e.Handled = HandleShortcut(e.KeyData);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        ConfigureSplitter();

        // Announce this window and start listening only once the handle exists, so a
        // request that arrives immediately can be marshalled onto the UI thread.
        InstanceRegistry.Register();
        instanceServer.Start();

        // Documents are parsed before the browser exists; DocumentView holds the result
        // and pushes it the moment the page reports ready.
        OpenAll(options.Files, options.InitialScroll);
        _ = InitializeViewAsync();
    }

    private async Task InitializeViewAsync()
    {
        try
        {
            await view.InitializeAsync(dark);
            view.Focus();
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException)
        {
            MessageBox.Show(this,
                "The Microsoft Edge WebView2 runtime could not be started, so documents cannot be "
                + "displayed.\n\nInstall the WebView2 Evergreen runtime from Microsoft and reopen "
                + $"the application.\n\nDetails: {ex.Message}",
                "Markdown Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ---- documents ----------------------------------------------------------

    private void OpenAll(IReadOnlyList<string> paths, double scroll = 0)
    {
        foreach (var path in paths)
        {
            OpenFile(path, scroll);
        }

        if (tabs.Count == 0)
        {
            ShowCurrent();
        }
    }

    private void OpenFile(string path, double scroll = 0)
    {
        var full = AppStateStore.Normalize(path);

        var existing = tabs.IndexOf(tab => tab.Tag is MarkdownFile file
            && string.Equals(file.Path, full, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            tabs.SelectedIndex = existing;
            return;
        }

        if (!File.Exists(full))
        {
            MessageBox.Show(this, $"Could not find {full}.", "Markdown Viewer",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MarkdownFile file;
        try
        {
            file = MarkdownFile.Open(full, this);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this, $"Could not open {full}.\n\n{ex.Message}", "Markdown Viewer",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        file.Scroll = scroll;
        file.IsFavorite = AppStateStore.IsFavorite(state, full);
        file.ChangedOnDisk += OnFileChangedOnDisk;
        files.Add(file);

        tabs.AddTab(new TabInfo(file.Name, file.Path, file) { Favorite = file.IsFavorite });
        AppStateStore.AddRecent(full);
    }

    private void CloseTab(int index)
    {
        if (index < 0 || index >= tabs.Count)
        {
            return;
        }

        if (tabs.Tabs[index].Tag is MarkdownFile file)
        {
            file.ChangedOnDisk -= OnFileChangedOnDisk;
            files.Remove(file);
            file.Dispose();
        }

        tabs.RemoveAt(index);

        // Closing the last document closes the window. Launching with no files is a valid
        // way to start, but having deliberately closed the last thing you were reading,
        // an empty frame is not a state worth leaving behind.
        if (tabs.Count == 0)
        {
            Close();
        }
    }

    /// <summary>
    /// Moves a tab into its own window. The document reopens in a separate process at
    /// the same scroll offset, under the cursor where it was dropped.
    /// </summary>
    private void DetachTab(int index, Point? screenLocation)
    {
        if (index < 0 || index >= tabs.Count || tabs.Tabs[index].Tag is not MarkdownFile file)
        {
            return;
        }

        // Dragging the only tab out would just relaunch the same window somewhere else.
        // Choosing it from the menu is explicit, so that case moves the document and
        // closes this window behind it.
        var isOnlyTab = tabs.Count == 1;
        if (isOnlyTab && screenLocation is not null)
        {
            return;
        }

        var start = new ProcessStartInfo(Environment.ProcessPath ?? Application.ExecutablePath)
        {
            UseShellExecute = false,
        };
        start.ArgumentList.Add("--new-window");
        start.ArgumentList.Add(file.Path);
        start.ArgumentList.Add("--scroll");
        start.ArgumentList.Add(file.Scroll.ToString(CultureInfo.InvariantCulture));

        if (screenLocation is { } point)
        {
            start.ArgumentList.Add("--at");
            start.ArgumentList.Add($"{point.X},{point.Y}");
        }

        try
        {
            Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not open a new window.\n\n{ex.Message}", "Markdown Viewer",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // No explicit Close here: handing over the only tab empties the strip, and
        // CloseTab shuts the window when that happens.
        CloseTab(index);
    }

    private void ShowCurrent()
    {
        var file = CurrentFile;

        if (file is null)
        {
            view.ShowDocument(EmptyStateHtml, 0);
            outline.SetOutline([]);
            notice.Dismiss();
            Text = "Markdown Viewer";
            return;
        }

        view.ShowDocument(file.Html, file.Scroll);
        outline.SetOutline(file.Outline);
        Text = $"{file.Name} — Markdown Viewer";

        // Put the caret where scrolling works. Without this the first Tab-order control
        // holds focus and Page Down moves the outline selection instead of the document.
        if (!findBar.Visible)
        {
            view.Focus();
        }

        // The notice always describes the visible document.
        if (file.IsStale)
        {
            PostChangeNotice(file);
        }
        else
        {
            notice.Dismiss();
        }
    }

    private void ReloadFile(MarkdownFile? file)
    {
        if (file is null)
        {
            return;
        }

        file.Reload();

        var index = TabIndexOf(file);
        if (index >= 0)
        {
            tabs.Tabs[index].Stale = false;
            tabs.Refresh(index);
        }

        if (ReferenceEquals(file, CurrentFile))
        {
            notice.Dismiss();
            ShowCurrent();
        }
    }

    private void OnFileChangedOnDisk(object? sender, EventArgs e)
    {
        if (sender is not MarkdownFile file)
        {
            return;
        }

        if (state.Preferences.AutoReload)
        {
            ReloadFile(file);
            return;
        }

        var index = TabIndexOf(file);
        if (index >= 0)
        {
            tabs.Tabs[index].Stale = true;
            tabs.Refresh(index);
        }

        // Only prompt for what the user is looking at. A background tab keeps its dot
        // and asks when they switch to it.
        if (ReferenceEquals(file, CurrentFile))
        {
            PostChangeNotice(file);
        }
    }

    /// <summary>
    /// A later launch handed us its files rather than opening a window of its own. It
    /// already granted us the foreground right, so raising the window here works.
    /// </summary>
    private void OnOpenRequestedByAnotherLaunch(object? sender, string[] paths)
    {
        OpenAll(paths);
        Win32.BringToFront(Handle);
    }

    private void PostChangeNotice(MarkdownFile file) =>
        notice.Post($"{file.Name} has changed on disk.", "Reload", "Ignore");

    private int TabIndexOf(MarkdownFile file) => tabs.IndexOf(tab => ReferenceEquals(tab.Tag, file));

    // ---- actions ------------------------------------------------------------

    private void PromptForFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open markdown file",
            Filter = "Markdown files|*.md;*.markdown;*.mdown;*.mkd;*.mdx|Text files|*.txt;*.text|All files|*.*",
            Multiselect = true,
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            OpenAll(dialog.FileNames);
        }
    }

    private void EditCurrent()
    {
        if (CurrentFile is not { } file)
        {
            return;
        }

        var editor = string.IsNullOrWhiteSpace(state.Preferences.EditorCommand)
            ? "notepad.exe"
            : state.Preferences.EditorCommand;

        try
        {
            Process.Start(new ProcessStartInfo(editor, [file.Path]) { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not start '{editor}'.\n\n{ex.Message}", "Markdown Viewer",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ChooseEditor()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose the editor to open documents with",
            Filter = "Programs|*.exe|All files|*.*",
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        state.Preferences.EditorCommand = dialog.FileName;
        AppStateStore.Update(s => s.Preferences.EditorCommand = dialog.FileName);
    }

    private void RevealCurrent()
    {
        if (CurrentFile is not { } file)
        {
            return;
        }

        try
        {
            // Explorer wants the switch and the path as one token.
            Process.Start(new ProcessStartInfo("explorer.exe")
            {
                Arguments = $"/select,\"{file.Path}\"",
                UseShellExecute = false,
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Explorer being unavailable is not worth a dialog.
        }
    }

    private void ToggleFavorite()
    {
        if (CurrentFile is not { } file)
        {
            return;
        }

        file.IsFavorite = AppStateStore.ToggleFavorite(file.Path);
        state = AppStateStore.Load();

        var index = TabIndexOf(file);
        if (index >= 0)
        {
            tabs.Tabs[index].Favorite = file.IsFavorite;
            tabs.Refresh(index);
        }
    }

    /// <summary>
    /// A link in the document. Sibling markdown opens as a tab; anything else is handed
    /// to the shell, restricted to schemes that cannot execute something unexpected.
    /// </summary>
    private void FollowLink(string href)
    {
        if (string.IsNullOrWhiteSpace(href))
        {
            return;
        }

        if (CurrentFile is { } current
            && LocalAssets.TryResolve(href, current.Directory, out var local)
            && File.Exists(local))
        {
            if (IsMarkdown(local))
            {
                OpenFile(local);
            }
            else
            {
                LaunchExternally(local);
            }

            return;
        }

        if (Uri.TryCreate(href, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https" or "mailto")
        {
            LaunchExternally(href);
        }
    }

    private void LaunchExternally(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not open {target}.\n\n{ex.Message}", "Markdown Viewer",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static bool IsMarkdown(string path) =>
        MarkdownExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private bool IsAssetAllowed(string path)
    {
        foreach (var file in files)
        {
            var root = file.Directory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // ---- menus --------------------------------------------------------------

    private void RefreshFileMenu()
    {
        // Other windows are separate processes, so the shared state may have moved on.
        state = AppStateStore.Load();
        FillPathMenu(recentMenu, state.Recent, "No recent files");
        FillPathMenu(favoritesMenu, state.Favorites, "No favorites yet");
    }

    private void FillPathMenu(ToolStripMenuItem parent, List<string> paths, string emptyText)
    {
        // Detach before disposing: disposing an item removes it from its owner, which
        // would mutate the collection mid-enumeration.
        var previous = parent.DropDownItems.Cast<ToolStripItem>().ToArray();
        parent.DropDownItems.Clear();
        foreach (var item in previous)
        {
            item.Dispose();
        }

        if (paths.Count == 0)
        {
            parent.DropDownItems.Add(new ToolStripMenuItem(emptyText) { Enabled = false });
            return;
        }

        foreach (var path in paths)
        {
            var entry = new ToolStripMenuItem($"{Path.GetFileName(path)}   {Path.GetDirectoryName(path)}")
            {
                // Kept in the list but not clickable: an unreachable network share is
                // temporarily unavailable, not permanently gone.
                Enabled = File.Exists(path),
                ToolTipText = path,
            };
            var target = path;
            entry.Click += (_, _) => OpenFile(target);
            parent.DropDownItems.Add(entry);
        }
    }

    private void RefreshDocumentMenu()
    {
        var file = CurrentFile;
        favoriteToggle.Text = file?.IsFavorite == true ? "Remove from &Favorites" : "Add to &Favorites";
        favoriteToggle.Enabled = file is not null;
    }

    private static ToolStripMenuItem Item(string text, Keys shortcut, Action action)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeys = shortcut };
        item.Click += (_, _) => action();
        return item;
    }

    // ---- theme --------------------------------------------------------------

    private void ApplyTheme()
    {
        palette = ThemePalette.For(dark);

        BackColor = palette.Window;
        ForeColor = palette.Text;

        menu.Renderer = new MenuRenderer(palette);
        menu.BackColor = palette.Window;
        menu.ForeColor = palette.Text;

        split.BackColor = palette.Border;
        split.Panel1.BackColor = palette.Surface;
        split.Panel2.BackColor = palette.Window;

        tabs.ApplyPalette(palette);
        outline.ApplyPalette(palette);
        findBar.ApplyPalette(palette);
        notice.ApplyPalette(palette);
        view.SetTheme(dark);

        if (IsHandleCreated)
        {
            Win32.SetTitleBarTheme(Handle, dark);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Win32.SetTitleBarTheme(Handle, dark);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        // Broadcast when the user flips light/dark in Settings.
        if (m.Msg == Win32.WM_SETTINGCHANGE
            && Marshal.PtrToStringAuto(m.LParam) == "ImmersiveColorSet")
        {
            var isDark = ThemePalette.IsSystemDark();
            if (isDark != dark)
            {
                dark = isDark;
                ApplyTheme();
            }
        }
    }

    private void SetOutlineVisible(bool visible)
    {
        split.Panel1Collapsed = !visible;
        ConfigureSplitter();

        if (state.Preferences.ShowOutline != visible)
        {
            state.Preferences.ShowOutline = visible;
            AppStateStore.Update(s => s.Preferences.ShowOutline = visible);
        }
    }

    /// <summary>
    /// SplitContainer validates its minimum sizes and splitter distance against its
    /// current width and throws when they do not fit — including from the MinSize
    /// setters themselves. So this runs only once the window has a real size, and
    /// bails out rather than throwing when the window is too narrow to hold both panes.
    /// </summary>
    private void ConfigureSplitter()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        var panel1Min = LogicalToDeviceUnits(140);
        var panel2Min = LogicalToDeviceUnits(240);
        if (split.Width < panel1Min + panel2Min + split.SplitterWidth)
        {
            return;
        }

        try
        {
            split.Panel1MinSize = panel1Min;
            split.Panel2MinSize = panel2Min;

            if (!split.Panel1Collapsed && split.SplitterDistance < panel1Min)
            {
                split.SplitterDistance = LogicalToDeviceUnits(220);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
        {
            // Leave the splitter wherever the layout put it.
        }
    }

    // ---- input --------------------------------------------------------------

    protected override bool ProcessCmdKey(ref Message message, Keys keyData) =>
        HandleShortcut(keyData) || base.ProcessCmdKey(ref message, keyData);

    /// <summary>
    /// Shared by the window and the browser. Keystrokes reach one or the other depending
    /// on where focus is, and both must behave the same.
    /// </summary>
    private bool HandleShortcut(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.O:
                PromptForFile();
                return true;
            case Keys.Control | Keys.W:
                CloseTab(tabs.SelectedIndex);
                return true;
            case Keys.Control | Keys.F:
                findBar.Open();
                return true;
            case Keys.Control | Keys.E:
                EditCurrent();
                return true;
            case Keys.Control | Keys.D:
                ToggleFavorite();
                return true;
            case Keys.F5:
                ReloadFile(CurrentFile);
                return true;
            case Keys.F3:
                view.StepFind(1);
                return true;
            case Keys.Shift | Keys.F3:
                view.StepFind(-1);
                return true;
            case Keys.Control | Keys.Tab when tabs.Count > 1:
                tabs.SelectedIndex = (tabs.SelectedIndex + 1) % tabs.Count;
                return true;
            case Keys.Control | Keys.Shift | Keys.Tab when tabs.Count > 1:
                tabs.SelectedIndex = (tabs.SelectedIndex - 1 + tabs.Count) % tabs.Count;
                return true;
            case Keys.Escape when findBar.Visible:
                findBar.Hide();
                return true;
            default:
                return false;
        }
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
        {
            OpenAll(paths);
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);

        // Records this as the most recently used window, so the next file the shell opens
        // lands here rather than in some window buried behind everything else.
        InstanceRegistry.Touch();

        // Changes noticed while the window was in the background are surfaced now, when
        // the user is actually looking.
        if (CurrentFile is { IsStale: true } file && !state.Preferences.AutoReload)
        {
            PostChangeNotice(file);
        }
    }

    // ---- window bounds ------------------------------------------------------

    private void ApplyStartupBounds()
    {
        StartPosition = FormStartPosition.Manual;

        var saved = state.Window;
        var bounds = saved is null
            ? DefaultBounds()
            : new Rectangle(saved.X, saved.Y, saved.Width, saved.Height);

        // A window saved on a monitor that is no longer attached must not open offscreen.
        if (!Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds)))
        {
            bounds = DefaultBounds();
        }

        // A torn-off tab opens under the cursor that dropped it.
        if (options.Location is { } point)
        {
            bounds.Location = new Point(point.X - (bounds.Width / 3), Math.Max(0, point.Y - 20));
        }

        Bounds = bounds;
        if (saved?.Maximized == true && options.Location is null)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private static Rectangle DefaultBounds()
    {
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        var size = new Size((int)(work.Width * 0.6), (int)(work.Height * 0.8));
        return new Rectangle(
            work.X + ((work.Width - size.Width) / 2),
            work.Y + ((work.Height - size.Height) / 2),
            size.Width, size.Height);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);

        var bounds = WindowState == FormWindowState.Normal ? Bounds : base.RestoreBounds;
        AppStateStore.Update(s => s.Window = new WindowBounds
        {
            X = bounds.X,
            Y = bounds.Y,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = WindowState == FormWindowState.Maximized,
        });

        // Stop attracting opens before tearing anything down, so a launch racing this
        // close falls through to the next window instead of vanishing.
        InstanceRegistry.Unregister();
        instanceServer.Dispose();

        foreach (var file in files)
        {
            file.Dispose();
        }

        files.Clear();
    }
}
