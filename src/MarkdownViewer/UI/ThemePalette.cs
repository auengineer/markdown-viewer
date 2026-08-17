using Microsoft.Win32;

namespace MarkdownViewer.UI;

/// <summary>
/// Colours for the WinForms chrome around the document. The document itself is themed
/// by CSS custom properties in the page; these two palettes are kept in step with the
/// values in viewer.css.
/// </summary>
internal sealed record ThemePalette(
    Color Window,
    Color Surface,
    Color Text,
    Color MutedText,
    Color Border,
    Color Accent,
    Color Hover,
    Color Selection)
{
    public static readonly ThemePalette Light = new(
        Window: Color.FromArgb(0xFF, 0xFF, 0xFF),
        Surface: Color.FromArgb(0xF6, 0xF8, 0xFA),
        Text: Color.FromArgb(0x1F, 0x23, 0x28),
        MutedText: Color.FromArgb(0x59, 0x63, 0x6E),
        Border: Color.FromArgb(0xD1, 0xD9, 0xE0),
        Accent: Color.FromArgb(0x09, 0x69, 0xDA),
        Hover: Color.FromArgb(0xEA, 0xEE, 0xF2),
        Selection: Color.FromArgb(0xDD, 0xE4, 0xEC));

    public static readonly ThemePalette Dark = new(
        Window: Color.FromArgb(0x0D, 0x11, 0x17),
        Surface: Color.FromArgb(0x15, 0x1B, 0x23),
        Text: Color.FromArgb(0xE6, 0xED, 0xF3),
        MutedText: Color.FromArgb(0x91, 0x98, 0xA1),
        Border: Color.FromArgb(0x3D, 0x44, 0x4D),
        Accent: Color.FromArgb(0x44, 0x93, 0xF8),
        Hover: Color.FromArgb(0x21, 0x26, 0x2D),
        Selection: Color.FromArgb(0x2A, 0x31, 0x3C));

    public static ThemePalette For(bool dark) => dark ? Dark : Light;

    /// <summary>Reads the OS "app" theme, which is the one that applies to application windows.</summary>
    public static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
