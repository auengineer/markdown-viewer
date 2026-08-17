using System.Diagnostics;
using System.Text.Json;
using MarkdownViewer.Rendering;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MarkdownViewer.UI;

/// <summary>
/// The rendering surface: one WebView2 per window, shared by every tab.
///
/// A WebView2 per tab would cost roughly 20 MB each. Instead the control hosts a single
/// shell page for the lifetime of the window and tabs swap documents through it.
/// </summary>
internal sealed class DocumentView : UserControl
{
    private readonly WebView2 browser = new() { Dock = DockStyle.Fill };
    private readonly Func<string, bool> isAssetAllowed;

    private bool dark;
    private bool ready;
    private string currentHtml = string.Empty;
    private double currentScroll;

    /// <param name="isAssetAllowed">
    /// Gates which files the page may pull off disk. A document can only reach images
    /// under a directory the user actually opened.
    /// </param>
    public DocumentView(Func<string, bool> isAssetAllowed)
    {
        this.isAssetAllowed = isAssetAllowed;
        Controls.Add(browser);
    }

    public event EventHandler<double>? ScrollChanged;
    public event EventHandler<string>? LinkActivated;
    public event EventHandler<FindResultEventArgs>? FindResultChanged;
    public event EventHandler<KeyEventArgs>? AcceleratorPressed;

    public double CurrentScroll => currentScroll;

    public async Task InitializeAsync(bool isDark)
    {
        dark = isDark;
        // Avoids a white flash before the page paints on a dark desktop.
        browser.DefaultBackgroundColor = ThemePalette.For(isDark).Window;

        var environment = await WebViewEnvironment.GetAsync().ConfigureAwait(true);
        await browser.EnsureCoreWebView2Async(environment).ConfigureAwait(true);

        var core = browser.CoreWebView2;
        var settings = core.Settings;
        settings.AreDefaultContextMenusEnabled = true;
        settings.IsStatusBarEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsBuiltInErrorPageEnabled = false;

        // Let file drops fall through to the window, which opens them as tabs. Left on,
        // the browser would try to navigate to the dropped file and replace the shell.
        browser.AllowExternalDrop = false;

        core.AddWebResourceRequestedFilter(LocalAssets.RequestFilter, CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.NewWindowRequested += OnNewWindowRequested;

        core.Navigate(LocalAssets.ShellUrl);
    }

    /// <summary>Shows a rendered document. Safe to call before the page is ready.</summary>
    public void ShowDocument(string html, double scroll)
    {
        currentHtml = html;
        currentScroll = scroll;
        if (ready)
        {
            Post(new RenderMessage(html, scroll));
        }
    }

    public void SetTheme(bool isDark)
    {
        dark = isDark;
        browser.DefaultBackgroundColor = ThemePalette.For(isDark).Window;
        if (ready)
        {
            Post(new ThemeMessage(isDark ? "dark" : "light"));
        }
    }

    public void ScrollToAnchor(string anchor) => Post(new ScrollToMessage(anchor));

    public void Find(string query, bool caseSensitive) => Post(new FindMessage(query, caseSensitive));

    public void StepFind(int delta) => Post(new FindStepMessage(delta));

    public void ClearFind() => Post(new CommandMessage("findClear"));

    public new void Focus() => browser.Focus();

    // ---- page messages ------------------------------------------------------

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        using var payload = JsonDocument.Parse(e.WebMessageAsJson);
        var root = payload.RootElement;
        if (!root.TryGetProperty("type", out var typeProperty))
        {
            return;
        }

        switch (typeProperty.GetString())
        {
            case "ready":
                // Also fires if the page is reloaded from the context menu, so the
                // current document is re-pushed rather than left blank.
                ready = true;
                Post(new ThemeMessage(dark ? "dark" : "light"));
                if (currentHtml.Length > 0)
                {
                    Post(new RenderMessage(currentHtml, currentScroll));
                }

                break;

            case "scroll":
                currentScroll = root.GetProperty("value").GetDouble();
                ScrollChanged?.Invoke(this, currentScroll);
                break;

            case "link":
                LinkActivated?.Invoke(this, root.GetProperty("href").GetString() ?? string.Empty);
                break;

            case "findResult":
                FindResultChanged?.Invoke(this, new FindResultEventArgs(
                    root.GetProperty("count").GetInt32(),
                    root.GetProperty("index").GetInt32()));
                break;

            case "shortcut":
                // Keystrokes land in the browser whenever the document has focus. The
                // WinForms host exposes no accelerator hook, so the page forwards the
                // combinations the window implements and they are replayed here.
                AcceleratorPressed?.Invoke(this,
                    new KeyEventArgs(ParseShortcut(root.GetProperty("combo").GetString())));
                break;
        }
    }

    private static Keys ParseShortcut(string? combo)
    {
        if (string.IsNullOrEmpty(combo))
        {
            return Keys.None;
        }

        var keys = Keys.None;
        foreach (var part in combo.Split('+'))
        {
            keys |= part switch
            {
                "ctrl" => Keys.Control,
                "shift" => Keys.Shift,
                "alt" => Keys.Alt,
                "escape" => Keys.Escape,
                "tab" => Keys.Tab,
                "f3" => Keys.F3,
                "f5" => Keys.F5,
                [var letter] when char.IsAsciiLetter(letter) => (Keys)char.ToUpperInvariant(letter),
                _ => Keys.None,
            };
        }

        return keys;
    }

    /// <summary>A document must never spawn a popup; hand the target to the shell instead.</summary>
    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        LinkActivated?.Invoke(this, e.Uri);
    }

    // ---- resource serving ---------------------------------------------------

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var core = browser.CoreWebView2;
        if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri))
        {
            return;
        }

        if (uri.AbsolutePath is "/" or "")
        {
            var shell = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(ShellPage.Build(dark)));
            e.Response = core.Environment.CreateWebResourceResponse(
                shell, 200, "OK", "Content-Type: text/html; charset=utf-8");
            return;
        }

        if (LocalAssets.TryReadRequest(uri, out var path) && isAssetAllowed(path) && File.Exists(path))
        {
            try
            {
                // Shared so the file stays editable while it is on screen.
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                e.Response = core.Environment.CreateWebResourceResponse(
                    stream, 200, "OK", "Content-Type: " + ContentTypeFor(path));
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Fall through to the 404 below.
            }
        }

        e.Response = core.Environment.CreateWebResourceResponse(null, 404, "Not Found", string.Empty);
    }

    private static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        ".bmp" => "image/bmp",
        ".ico" => "image/x-icon",
        ".avif" => "image/avif",
        ".mp4" => "video/mp4",
        ".webm" => "video/webm",
        _ => "application/octet-stream",
    };

    private void Post<T>(T message)
    {
        if (browser.CoreWebView2 is null)
        {
            return;
        }

        var json = message switch
        {
            RenderMessage m => JsonSerializer.Serialize(m, MessageJson.Default.RenderMessage),
            ThemeMessage m => JsonSerializer.Serialize(m, MessageJson.Default.ThemeMessage),
            ScrollToMessage m => JsonSerializer.Serialize(m, MessageJson.Default.ScrollToMessage),
            FindMessage m => JsonSerializer.Serialize(m, MessageJson.Default.FindMessage),
            FindStepMessage m => JsonSerializer.Serialize(m, MessageJson.Default.FindStepMessage),
            CommandMessage m => JsonSerializer.Serialize(m, MessageJson.Default.CommandMessage),
            _ => throw new UnreachableException($"Unhandled message type {typeof(T)}."),
        };

        browser.CoreWebView2.PostWebMessageAsJson(json);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            browser.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal sealed class FindResultEventArgs(int count, int index) : EventArgs
{
    public int Count { get; } = count;

    /// <summary>One-based position of the active match, or zero when there are none.</summary>
    public int Index { get; } = index;
}
