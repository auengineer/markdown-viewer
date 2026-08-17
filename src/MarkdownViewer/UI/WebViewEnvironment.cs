using MarkdownViewer.App;
using Microsoft.Web.WebView2.Core;

namespace MarkdownViewer.UI;

/// <summary>
/// The one WebView2 environment this process uses.
///
/// Every process points at the same user data folder, which is what lets Windows back
/// all of them with a single browser process. A torn-off window therefore costs its own
/// shell rather than another ~120 MB of browser. The arguments must stay identical
/// across processes — WebView2 refuses to share a browser process between environments
/// configured differently.
/// </summary>
internal static class WebViewEnvironment
{
    private static Task<CoreWebView2Environment>? creation;

    public static Task<CoreWebView2Environment> GetAsync() =>
        creation ??= CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: AppPaths.WebViewDataDirectory,
            options: new CoreWebView2EnvironmentOptions());
}
