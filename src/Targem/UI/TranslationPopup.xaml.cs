using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Targem.Core;
using Targem.Engines;
using Targem.Interop;

namespace Targem.UI;

/// <summary>What the popup needs from the app.</summary>
public interface IPopupHost
{
    AppSettings Settings { get; }
    void Retranslate(string text, string? engineId, string? target);
    void TranslateClipboard();
    void OpenSettings();
    void PopupHidden();
}

public partial class TranslationPopup : Window
{
    private const double OuterMargin = 28; // shadow margin (14 each side)
    private const string IconCopy = "", IconCheck = "", IconPin = "", IconPinned = "";

    private readonly IPopupHost _host;
    private readonly DispatcherTimer _copyFeedback;
    private bool _suppressSelection;
    private string _source = "";
    private string? _engineOverride;
    private string? _targetOverride;
    private TranslationOutcome? _outcome;

    public TranslationPopup(IPopupHost host)
    {
        _host = host;
        InitializeComponent();
        _copyFeedback = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _copyFeedback.Tick += (_, _) => { _copyFeedback.Stop(); CopyButton.Content = IconCopy; };

        Deactivated += (_, _) =>
        {
            if (_host.Settings.CloseOnFocusLoss && !IsPinned) HidePopup();
        };
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseWheel += OnPreviewMouseWheel;
        SizeChanged += (_, _) => { if (IsVisible) WindowPlacement.KeepOnScreen(this); };
    }

    public bool IsPinned => PinButton.IsChecked == true;

    // ---------- Public API used by the controller ----------

    /// <summary>Starts a fresh translation session (new selection): clears per-session overrides.</summary>
    public void BeginNew(string source)
    {
        _engineOverride = null;
        _targetOverride = null;
        _outcome = null;
        SetSource(source);
        SourceToggle.IsChecked = _host.Settings.ShowSourceText;
        SourcePanel.Visibility = SourceToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowAt((int X, int Y) anchor, bool reposition)
    {
        var s = _host.Settings;
        RefreshChoices();

        if (!IsVisible)
        {
            SizeToContent = SizeToContent.Height;
            Width = s.PopupWidth;
            Left = -32000;
            Top = -32000;
            Show();
            reposition = true;
        }

        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        MaxHeight = Math.Min(s.PopupMaxHeight, WindowPlacement.WorkAreaHeightDip(anchor, dpi) * 0.9) + OuterMargin;
        UpdateLayout();
        if (reposition) WindowPlacement.PlaceNear(this, anchor);
        Activate();
        Focus();
    }

    public void ShowLoading(string source)
    {
        SetSource(source);
        DirectionText.Text = "מתרגם…";
        NoticeBar.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        ResultScroll.Visibility = Visibility.Collapsed;
        LoadingPanel.Visibility = Visibility.Visible;
        CopyButton.IsEnabled = false;
    }

    public void ShowResult(TranslationOutcome outcome)
    {
        _outcome = outcome;
        LoadingPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        ResultScroll.Visibility = Visibility.Visible;
        CopyButton.IsEnabled = true;

        var from = outcome.DetectedSource is null ? "זוהה אוטומטית" : Languages.NameOf(outcome.DetectedSource);
        DirectionText.Text = $"{from}  ←  {Languages.NameOf(outcome.Target)}";

        NoticeText.Text = outcome.Notice ?? "";
        NoticeBar.Visibility = outcome.Notice is null ? Visibility.Collapsed : Visibility.Visible;

        RenderSegments(outcome);
        SelectEngine(outcome.EngineId);
        SelectTarget(outcome.Target);
        ResultScroll.ScrollToTop();
    }

    public void ShowError(string message, bool offerClipboard)
    {
        _outcome = null;
        LoadingPanel.Visibility = Visibility.Collapsed;
        ResultScroll.Visibility = Visibility.Collapsed;
        NoticeBar.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Visible;
        CopyButton.IsEnabled = false;
        DirectionText.Text = "לא ניתן לתרגם";
        ErrorText.Text = message;
        RetryButton.Visibility = string.IsNullOrWhiteSpace(_source) ? Visibility.Collapsed : Visibility.Visible;
        ClipboardButton.Visibility = offerClipboard ? Visibility.Visible : Visibility.Collapsed;
    }

    public void HidePopup()
    {
        if (!IsVisible) return;
        Hide();
        _host.PopupHidden();
    }

    // ---------- Rendering ----------

    private void RenderSegments(TranslationOutcome outcome)
    {
        ResultPanel.Children.Clear();
        var rtl = Languages.IsRtl(outcome.Target);
        var fontSize = _host.Settings.FontSize;

        foreach (var seg in outcome.Segments)
        {
            if (seg.Kind == SegmentKind.Code)
            {
                var code = StripFences(seg.Text);
                if (code.Length == 0) continue;
                ResultPanel.Children.Add(new Border
                {
                    Background = (Brush)FindResource("Targem.CodeBg"),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 6, 0, 6),
                    FlowDirection = FlowDirection.LeftToRight,
                    Child = new TextBox
                    {
                        Style = (Style)FindResource("ReadOnlyText"),
                        Text = code,
                        FontFamily = (FontFamily)FindResource("CodeFont"),
                        FontSize = Math.Max(10, fontSize - 2),
                        Foreground = (Brush)FindResource("Targem.CodeText"),
                    },
                });
            }
            else
            {
                var text = seg.Text.Trim('\n');
                if (text.Length == 0) continue;
                ResultPanel.Children.Add(new TextBox
                {
                    Style = (Style)FindResource("ReadOnlyText"),
                    Text = text,
                    FontSize = fontSize,
                    FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                    TextAlignment = TextAlignment.Left, // = start edge in either direction
                    Margin = new Thickness(0, 2, 0, 2),
                });
            }
        }
        CountText.Text = $"{_source.Length:N0} תווים";
    }

    private static string StripFences(string code)
    {
        var lines = code.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList();
        if (lines.Count > 0 && lines[0].TrimStart().StartsWith("```", StringComparison.Ordinal)) lines.RemoveAt(0);
        if (lines.Count > 0 && lines[^1].TrimStart().StartsWith("```", StringComparison.Ordinal)) lines.RemoveAt(lines.Count - 1);
        return string.Join("\n", lines);
    }

    private void SetSource(string source)
    {
        _source = source;
        if (SourceBox.Text != source) SourceBox.Text = source;
        var script = Languages.GuessByScript(source);
        SourceBox.FlowDirection = Languages.IsRtl(script) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        CountText.Text = source.Length == 0 ? "" : $"{source.Length:N0} תווים";
    }

    private void RefreshChoices()
    {
        _suppressSelection = true;
        try
        {
            var s = _host.Settings;
            EngineBox.Items.Clear();
            foreach (var engine in EngineRegistry.All)
            {
                bool ready = engine.IsConfigured(s.Engine(engine.Info.Id));
                EngineBox.Items.Add(new ComboBoxItem
                {
                    Content = ready ? engine.Info.Name : engine.Info.Name + " (לא מוגדר)",
                    Tag = engine.Info.Id,
                    IsEnabled = ready,
                });
            }

            if (TargetBox.Items.Count == 0)
            {
                foreach (var lang in Languages.All)
                    TargetBox.Items.Add(new ComboBoxItem { Content = lang.HebrewName, Tag = lang.Code });
            }
            SelectEngine(_engineOverride ?? s.PrimaryEngine);
            SelectTarget(_targetOverride ?? s.TargetLanguage);
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private void SelectEngine(string id) => SelectByTag(EngineBox, id);
    private void SelectTarget(string code) => SelectByTag(TargetBox, code);

    private void SelectByTag(ComboBox box, string tag)
    {
        var prev = _suppressSelection;
        _suppressSelection = true;
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag);
        _suppressSelection = prev;
    }

    // ---------- Actions ----------

    private void CopyAll()
    {
        if (_outcome is null) return;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetText(_outcome.PlainText);
                CopyButton.Content = IconCheck;
                _copyFeedback.Stop();
                _copyFeedback.Start();
                return;
            }
            catch (COMException)
            {
                Thread.Sleep(40);
            }
        }
    }

    private void Retranslate() => _host.Retranslate(_source, _engineOverride, _targetOverride);

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (e.Key == Key.Escape)
        {
            HidePopup();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.C && !(Keyboard.FocusedElement is TextBox { SelectionLength: > 0 }))
        {
            CopyAll();
            e.Handled = true;
        }
        else if (ctrl && (e.Key is Key.OemPlus or Key.Add))
        {
            ChangeFontSize(+1);
            e.Handled = true;
        }
        else if (ctrl && (e.Key is Key.OemMinus or Key.Subtract))
        {
            ChangeFontSize(-1);
            e.Handled = true;
        }
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        ChangeFontSize(e.Delta > 0 ? +1 : -1);
        e.Handled = true;
    }

    private void ChangeFontSize(int delta)
    {
        var s = _host.Settings;
        s.FontSize = Math.Clamp(s.FontSize + delta, 10, 32);
        if (_outcome is not null) RenderSegments(_outcome);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e) => CopyAll();

    private void PinButton_Click(object sender, RoutedEventArgs e) =>
        PinButton.Content = IsPinned ? IconPinned : IconPin;

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => _host.OpenSettings();

    private void CloseButton_Click(object sender, RoutedEventArgs e) => HidePopup();

    private void RetryButton_Click(object sender, RoutedEventArgs e) => Retranslate();

    private void ClipboardButton_Click(object sender, RoutedEventArgs e) => _host.TranslateClipboard();

    private void SourceToggle_Click(object sender, RoutedEventArgs e)
    {
        SourcePanel.Visibility = SourceToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (SourceToggle.IsChecked == true) SourceBox.Focus();
    }

    private void RetranslateSource_Click(object sender, RoutedEventArgs e)
    {
        _source = SourceBox.Text;
        Retranslate();
    }

    private void SourceBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _source = SourceBox.Text;
            Retranslate();
            e.Handled = true;
        }
    }

    private void EngineBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection || EngineBox.SelectedItem is not ComboBoxItem { Tag: string id }) return;
        _engineOverride = id;
        Retranslate();
    }

    private void TargetBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection || TargetBox.SelectedItem is not ComboBoxItem { Tag: string code }) return;
        _targetOverride = code;
        Retranslate();
    }

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, 1600);
        if (Math.Abs(e.VerticalChange) > 0.5)
        {
            SizeToContent = SizeToContent.Manual;
            Height = Math.Clamp(ActualHeight + e.VerticalChange, MinHeight, MaxHeight);
        }
    }

    private void ResizeGrip_DragCompleted(object sender, DragCompletedEventArgs e) =>
        _host.Settings.PopupWidth = Math.Round(Width);
}
