using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Targem.Core;

namespace Targem.UI;

/// <summary>
/// Applies light/dark: WPF Fluent ThemeMode for standard controls, plus the app's own
/// brushes (Targem.*) used by custom surfaces via DynamicResource.
/// </summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }

    public static void Apply(ThemePreference preference)
    {
        IsDark = preference switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => SystemUsesDarkApps(),
        };

        var app = Application.Current;
        app.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;

        var p = IsDark ? Dark : Light;
        foreach (var (key, color) in p)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            app.Resources[key] = brush;
        }
    }

    private static bool SystemUsesDarkApps()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return false;
        }
    }

    private static readonly (string Key, string Color)[] Light =
    [
        ("Targem.Surface", "#FFFFFF"),
        ("Targem.Header", "#F5F6F8"),
        ("Targem.Border", "#D5DAE1"),
        ("Targem.Divider", "#E6E9EE"),
        ("Targem.Text", "#1F2328"),
        ("Targem.TextMuted", "#5F6873"),
        ("Targem.Accent", "#2563EB"),
        ("Targem.AccentText", "#FFFFFF"),
        ("Targem.Hover", "#E8EBF0"),
        ("Targem.Pressed", "#DCE0E6"),
        ("Targem.CodeBg", "#F3F4F6"),
        ("Targem.CodeText", "#24292F"),
        ("Targem.ErrorBg", "#FDECEC"),
        ("Targem.ErrorText", "#B42318"),
        ("Targem.NoticeBg", "#FFF6DB"),
        ("Targem.NoticeText", "#7A4E00"),
        ("Targem.SuccessText", "#1A7F37"),
        ("Targem.Badge", "#EAF1FE"),
        ("Targem.BadgeText", "#1D4ED8"),
        ("Targem.Card", "#FFFFFF"),
        ("Targem.Page", "#F3F4F7"),
        ("Targem.Selection", "#9DBDF5"),
    ];

    private static readonly (string Key, string Color)[] Dark =
    [
        ("Targem.Surface", "#202329"),
        ("Targem.Header", "#272B32"),
        ("Targem.Border", "#3B414A"),
        ("Targem.Divider", "#30353D"),
        ("Targem.Text", "#E7E9EC"),
        ("Targem.TextMuted", "#9BA4AE"),
        ("Targem.Accent", "#5B8DEF"),
        ("Targem.AccentText", "#FFFFFF"),
        ("Targem.Hover", "#323840"),
        ("Targem.Pressed", "#3A414A"),
        ("Targem.CodeBg", "#17191D"),
        ("Targem.CodeText", "#D7DBE0"),
        ("Targem.ErrorBg", "#3B2222"),
        ("Targem.ErrorText", "#FF9B90"),
        ("Targem.NoticeBg", "#3A321F"),
        ("Targem.NoticeText", "#F2C76E"),
        ("Targem.SuccessText", "#5FD27A"),
        ("Targem.Badge", "#24324A"),
        ("Targem.BadgeText", "#9DBDF5"),
        ("Targem.Card", "#25292F"),
        ("Targem.Page", "#1B1E22"),
        ("Targem.Selection", "#2F5DB8"),
    ];
}
