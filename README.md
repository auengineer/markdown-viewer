# Markdown Viewer

A small, fast markdown viewer for Windows. Open a file, read it, hand it to an editor
when you want to change something.

## Requirements

- Windows 10 1809 or later
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- Microsoft Edge WebView2 runtime — already present on Windows 11 and on any Windows 10
  machine kept up to date

## Build and run

```powershell
dotnet build MarkdownViewer.slnx
.\src\MarkdownViewer\bin\Debug\net10.0-windows\MarkdownViewer.exe samples\showcase.md
```

To produce a standalone executable that needs no .NET runtime installed (~90 MB):

```powershell
dotnet publish src\MarkdownViewer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## What it does

**Tabs.** Open several documents at once; a file opened from the shell joins the window you
were last using rather than starting another copy of the application. Drag a tab off the
strip to move it into its own window, or use *Document → Open in New Window*. Torn-off
windows are separate processes, so one huge document cannot stall the others.

Closing the last tab closes the window. Launching with no arguments still gives you an empty
window, and Ctrl+W does nothing there — an empty frame is fine to start in, just not
somewhere to be left after deliberately closing what you were reading.

**Edit.** *Document → Edit* (Ctrl+E) opens the file in Notepad. Point it at any other
editor with *Document → Choose Editor…*.

**Change detection.** Every open file is watched. When something else writes to it, the
tab gets a dot and a bar offers to reload. Notifications are gated on a content hash, so
tools that touch a file without changing it stay quiet. *View → Reload Changed Files
Automatically* skips the prompt entirely.

**Themes.** Follows the Windows light/dark setting, including the title bar, and switches
live without reloading the document or losing your place.

**Recents and favourites.** The File menu keeps the last 15 documents. Ctrl+D marks the
current one a favourite, which pins it to the Favorites menu and stars its tab. Both are
shared across every open window.

**Outline.** A heading tree beside the document; click to jump. Toggle it in the View menu.

**Find.** Ctrl+F searches the rendered text, highlighting every match without touching the
document.

**Code.** Fenced blocks are highlighted for around twenty languages, offline — nothing is
fetched from a CDN.

## Keyboard

| Shortcut | Action |
|---|---|
| Ctrl+O | Open |
| Ctrl+W | Close tab; exits if it was the last one |
| Ctrl+Tab / Ctrl+Shift+Tab | Next / previous tab |
| Ctrl+F | Find |
| F3 / Shift+F3 | Next / previous match |
| Esc | Close find bar |
| Ctrl+E | Open in editor |
| Ctrl+D | Toggle favourite |
| F5 | Reload from disk |

Shortcuts work whether focus is in the document or the window chrome.

## Opening files

Pass paths on the command line, drop files onto the window, or use File → Open. The app
does not register itself as the handler for `.md`, so double-clicking a file in Explorer
will not open it here unless you pick it via *Open with*.

```
MarkdownViewer.exe <file>... [--new-window] [--scroll <offset>] [--at <x>,<y>]
```

**Opening a file joins the window you are already using.** Launching the executable with a
path hands it to a running window over a named pipe and exits without creating a window of
its own — the document arrives as a new tab. That costs about 60 ms rather than the ~400 ms
a fresh window and WebView2 would take.

With several windows open, the file goes to the one you used most recently. Each window
keeps a marker file under `%LOCALAPPDATA%\MarkdownViewer\Instances\` named after its process
id, whose timestamp is its last activation; a launch reads that directory, sorts by
timestamp, and offers the file to each window in turn until one answers. Markers left by a
crashed window are swept on every launch, so they never cost a connect timeout.

Two deliberate exceptions:

- `--new-window` always creates a real process. Tear-off relies on it.
- Launching with no file arguments opens a new empty window rather than focusing an
  existing one, which is the simplest way to get a second window.

The pipe uses `PipeOptions.CurrentUserOnly`, so only the account that created it can
connect, and incoming paths are validated as existing fully-qualified files before being
opened.

## Where state lives

- `%APPDATA%\MarkdownViewer\state.json` — recents, favourites, preferences, window size
- `%LOCALAPPDATA%\MarkdownViewer\WebView2\` — browser cache
- `%LOCALAPPDATA%\MarkdownViewer\Instances\` — one marker per open window, for routing opens

Deleting either is safe.

## How it is put together

Three decisions account for most of the performance:

**One WebView2 per window, not per tab.** A tab holds a path, its markdown, and a scroll
offset — a few kilobytes. Switching tabs pushes new HTML into the existing browser. A
WebView2 per tab would cost roughly 20 MB each.

**Every process shares one WebView2 user-data folder.** Windows then backs all windows
with a single browser process, so an extra window costs ~30 MB rather than ~150 MB. This
is what makes separate-process tear-off affordable.

**Documents arrive as HTML fragments over the message channel.** The shell page loads once
and never navigates; tab switches swap `innerHTML`. Navigating instead would re-parse the
shell and re-run the highlighter every time.

```
src/MarkdownViewer/
├─ App/          paths, persisted state, command line, instance hand-off
├─ Documents/    open files and their watchers
├─ Rendering/    Markdig pipeline, shell page, embedded CSS/JS
├─ UI/           window, tab strip, outline, find bar, theming
├─ Interop/      the one Win32 call, for the dark title bar
└─ app.ico       generated; see tools/generate-icon.ps1
```

## The icon

A rounded tile split down the middle — light left, dark right, with the markdown M-arrow
inverting across an accent-blue seam. The split is the point: the application follows the
OS light/dark setting, and the icon says so.

It is drawn as vector geometry on a 128-unit grid and rasterised per size, so 16px gets its
own render with thicker strokes and no border rather than a muddy downscale. Regenerate
after editing the geometry:

```powershell
powershell -ExecutionPolicy Bypass -File tools\generate-icon.ps1
```

That rewrites `src/MarkdownViewer/app.ico` and drops contact sheets in `tools/preview/` for
checking the result at real sizes on both light and dark backgrounds. Frames at 64px and
below are written as uncompressed DIBs; PNG compression is used only at 128px and above,
where it earns its keep. GDI+ cannot decode PNG-compressed icon frames at all, so a
PNG-only icon looks fine in Explorer but returns noise to any tool built on
`System.Drawing`.

Markdown is parsed by [Markdig](https://github.com/xoofx/markdig) with a deliberately
GitHub-shaped extension set. Citations, custom containers and maths are left off on
purpose: they reinterpret ordinary characters like `$` and `""`, so documents written for
GitHub would render differently here for no benefit.

Documents may legitimately contain raw HTML, so the page runs under a strict CSP with a
per-load nonce. Our two scripts run; anything a document brings with it does not, and
`default-src 'none'` keeps a document from reaching the network except for images.

## Markdown flavours

**CommonMark** is fully supported — Markdig passes the CommonMark spec suite.

**GitHub Flavored Markdown** is supported: pipe tables with alignment, task lists,
`~~strikethrough~~`, bare autolinks, footnotes, and GitHub-style heading anchors. Two
deviations:

- `~single tilde~` is strikethrough on GitHub but renders as literal text here — Markdig
  implements double-tilde only.
- GFM's `tagfilter` is not implemented, but the Content Security Policy blocks scripts
  outright, which covers the same intent more strictly.

**Pandoc markdown** is only partly supported. Definition lists, grid tables, footnotes and
YAML metadata blocks work. These do not, and render as literal text:

- inline and block math (`$…$`, `$$…$$`)
- citations (`[@key]`)
- fenced divs (`::: warning`)
- attribute blocks and bracketed spans (`{#id .class}`, `[text]{.class}`)
- abbreviations, smart punctuation, line blocks
- simple tables, which misparse rather than degrading cleanly

Superscript and subscript (`x^2^`, `H~2~O`) are deliberately off. Enabling them claims `^`
and `~`, which reads a single-tilde `~word~` as subscript where GitHub means strikethrough,
and swallows carets inside LaTeX so math source is corrupted rather than shown as written.
Use raw `<sup>`/`<sub>` if you need them.

## Limitations

- Images referenced from raw HTML (`<img src="...">`) are not rewritten to resolve
  relative paths; markdown image syntax is.
- Mermaid and LaTeX blocks render as plain code.
- No `.md` shell association (see above).
