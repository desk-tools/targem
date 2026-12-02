using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Targem.Core;
using Targem.Engines;
using Targem.Interop;

namespace Targem.UI;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _working;
    private readonly Func<AppSettings> _live;
    private readonly Func<AppSettings, IReadOnlyList<string>> _apply;
    private readonly List<EngineCard> _cards = new();
    private double _initialFontSize, _initialWidth;

    /// <param name="live">Current app settings; the popup may change font size / width while this window is open.</param>
    /// <param name="apply">Saves and applies settings; returns problems to show (empty = success).</param>
    public SettingsWindow(Func<AppSettings> live, Func<AppSettings, IReadOnlyList<string>> apply)
    {
        _live = live;
        _working = live().Clone();
        _apply = apply;
        InitializeComponent();
        Load();
    }

    public void ShowEnginesTab() => Tabs.SelectedIndex = 1;

    private void Load()
    {
        var s = _working;

        HotkeyInput.Hotkey = Hotkey.Parse(s.Hotkey);
        ClipboardHotkeyInput.Hotkey = Hotkey.Parse(s.ClipboardHotkey);

        FillLanguages(TargetLangBox, s.TargetLanguage, includeAuto: false);
        FillLanguages(SourceLangBox, s.SourceLanguage, includeAuto: true);
        FillLanguages(ReverseLangBox, s.ReverseLanguage, includeAuto: false);
        ReverseCheck.IsChecked = s.ReverseWhenSameLanguage;

        ProtectCheck.IsChecked = s.ProtectTechnicalTerms;
        CloseOnFocusCheck.IsChecked = s.CloseOnFocusLoss;
        ShowSourceCheck.IsChecked = s.ShowSourceText;
        StartupCheck.IsChecked = s.StartWithWindows;
        FontSizeSlider.Value = s.FontSize;
        WidthSlider.Value = s.PopupWidth;
        MaxHeightSlider.Value = s.PopupMaxHeight;
        _initialFontSize = FontSizeSlider.Value;
        _initialWidth = WidthSlider.Value;
        ThemeBox.SelectedItem = ThemeBox.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == s.Theme.ToString());

        foreach (var engine in EngineRegistry.All)
        {
            PrimaryEngineBox.Items.Add(new ComboBoxItem { Content = engine.Info.Name, Tag = engine.Info.Id });
            var card = new EngineCard(engine, s.Engine(engine.Info.Id));
            _cards.Add(card);
            EngineCardsPanel.Children.Add(card);
        }
        PrimaryEngineBox.SelectedItem = PrimaryEngineBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => (string)i.Tag == s.PrimaryEngine) ?? PrimaryEngineBox.Items[0];
        FallbackCheck.IsChecked = s.UseFallback;

        var version = typeof(SettingsWindow).Assembly.GetName().Version;
        AboutTitle.Text = $"תרגם {version?.ToString(3)}";
        UsageText.Text =
            $"1. מסמנים טקסט בכל תוכנה: דפדפן, Word, טרמינל, Claude Code.\n" +
            $"2. לוחצים {s.Hotkey}. חלונית התרגום נפתחת ליד העכבר.\n" +
            "3. Esc או לחיצה מחוץ לחלונית סוגרים אותה. הנעץ מצמיד אותה.\n" +
            "4. Ctrl+C בחלונית מעתיק את כל התרגום. Ctrl+גלגלת משנה את גודל הגופן.\n" +
            "5. בתחתית החלונית אפשר להחליף מנוע או שפת יעד, ולערוך את טקסט המקור.";
    }

    private static void FillLanguages(ComboBox box, string selected, bool includeAuto)
    {
        if (includeAuto) box.Items.Add(new ComboBoxItem { Content = "זיהוי אוטומטי", Tag = Languages.Auto });
        foreach (var lang in Languages.All)
            box.Items.Add(new ComboBoxItem { Content = lang.HebrewName, Tag = lang.Code });
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected) ?? box.Items[0];
    }

    private static string SelectedTag(ComboBox box) => (string)((ComboBoxItem)box.SelectedItem).Tag;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = _working.Clone();

        if (HotkeyInput.Hotkey is not { } hotkey)
        {
            ShowStatus("צריך להגדיר קיצור מקלדת לתרגום טקסט מסומן.", error: true);
            return;
        }
        var clipHotkey = ClipboardHotkeyInput.Hotkey;
        if (clipHotkey is not null && clipHotkey == hotkey)
        {
            ShowStatus("שני הקיצורים זהים. צריך לבחור צירופי מקשים שונים.", error: true);
            return;
        }
        s.Hotkey = hotkey.ToString();
        s.ClipboardHotkey = clipHotkey?.ToString() ?? "";

        s.TargetLanguage = SelectedTag(TargetLangBox);
        s.SourceLanguage = SelectedTag(SourceLangBox);
        s.ReverseLanguage = SelectedTag(ReverseLangBox);
        s.ReverseWhenSameLanguage = ReverseCheck.IsChecked == true;
        s.ProtectTechnicalTerms = ProtectCheck.IsChecked == true;
        s.CloseOnFocusLoss = CloseOnFocusCheck.IsChecked == true;
        s.ShowSourceText = ShowSourceCheck.IsChecked == true;
        s.StartWithWindows = StartupCheck.IsChecked == true;
        // Untouched sliders keep whatever the popup set meanwhile (Ctrl+wheel, drag-resize).
        s.FontSize = FontSizeSlider.Value != _initialFontSize ? FontSizeSlider.Value : _live().FontSize;
        s.PopupWidth = WidthSlider.Value != _initialWidth ? WidthSlider.Value : _live().PopupWidth;
        s.PopupMaxHeight = MaxHeightSlider.Value;
        s.Theme = Enum.Parse<ThemePreference>(SelectedTag(ThemeBox));
        s.UseFallback = FallbackCheck.IsChecked == true;
        s.PrimaryEngine = SelectedTag(PrimaryEngineBox);

        foreach (var card in _cards)
            s.Engines[card.Engine.Info.Id] = card.BuildConfig();

        var primary = _cards.First(c => c.Engine.Info.Id == s.PrimaryEngine);
        if (!primary.IsReady)
        {
            ShowEnginesTab();
            ShowStatus($"המנוע הראשי \"{primary.Engine.Info.Name}\" עדיין לא מוגדר. צריך להזין מפתח או לבחור מנוע אחר.", error: true);
            return;
        }

        IReadOnlyList<string> problems;
        try
        {
            problems = _apply(s);
        }
        catch (Exception ex)
        {
            Log.Error("Saving settings failed", ex);
            ShowStatus("השמירה נכשלה: " + ex.Message, error: true);
            return;
        }

        if (problems.Count > 0)
        {
            ShowStatus("נשמר, אבל: " + string.Join(" ", problems), error: true);
            return;
        }
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void ShowStatus(string text, bool error)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "Targem.ErrorText" : "Targem.SuccessText");
    }

    private void OpenSettingsFolder_Click(object sender, RoutedEventArgs e) => OpenPath(SettingsStore.Folder);

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(Log.FilePath))
        {
            ShowStatus("קובץ היומן ריק. לא נרשמו שגיאות.", error: false);
            return;
        }
        OpenPath(Log.FilePath);
    }

    private static void OpenPath(string path)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("Opening path failed", ex);
        }
    }
}
