using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Targem.Core;
using Targem.Engines;

namespace Targem.UI;

public partial class EngineCard : UserControl
{
    private readonly EngineConfig _original;

    public EngineCard(TranslationEngine engine, EngineConfig config)
    {
        Engine = engine;
        _original = config;
        InitializeComponent();

        var info = engine.Info;
        NameText.Text = info.Name;
        BadgeText.Text = info.Badge;
        DescriptionText.Text = info.Description;

        Show(info.Fields.Contains(EngineField.ApiKey), KeyLabel, KeyRow);
        Show(info.Fields.Contains(EngineField.Region), RegionLabel, RegionRow);
        Show(info.Fields.Contains(EngineField.Endpoint), EndpointLabel, EndpointRow);
        Show(info.Fields.Contains(EngineField.Email), EmailLabel, EmailRow);
        if (info.Fields.Count == 0) FieldsGrid.Visibility = Visibility.Collapsed;
        if (info.Id == "libretranslate") KeyLabel.Text = "מפתח API (לא חובה)";

        KeyBox.Password = config.ApiKey ?? "";
        RegionBox.Text = config.Region ?? "";
        EndpointBox.Text = config.Endpoint ?? "";
        EmailBox.Text = config.Email ?? "";
        FallbackCheck.IsChecked = config.Enabled;
        SignupButton.Visibility = info.SignupUrl is null ? Visibility.Collapsed : Visibility.Visible;
        if (!info.RequiresKey && info.Id != "libretranslate") SignupButton.Content = "מידע על המכסה";

        KeyBox.PasswordChanged += (_, _) => UpdateStatus();
        KeyPlainBox.TextChanged += (_, _) => UpdateStatus();
        EndpointBox.TextChanged += (_, _) => UpdateStatus();
        UpdateStatus();
    }

    public TranslationEngine Engine { get; }

    private string CurrentKey => ShowKeyToggle.IsChecked == true ? KeyPlainBox.Text : KeyBox.Password;

    /// <summary>Config reflecting the current (unsaved) field values.</summary>
    public EngineConfig BuildConfig()
    {
        var cfg = _original.Clone();
        cfg.ApiKey = CurrentKey;
        cfg.Region = NullIfBlank(RegionBox.Text);
        cfg.Endpoint = NullIfBlank(EndpointBox.Text);
        cfg.Email = NullIfBlank(EmailBox.Text);
        cfg.Enabled = FallbackCheck.IsChecked == true;
        return cfg;
    }

    public bool IsReady => Engine.IsConfigured(BuildConfig());

    private void UpdateStatus()
    {
        bool ready = IsReady;
        StatusText.Text = ready ? "✓ זמין" : "לא מוגדר";
        StatusText.Foreground = (Brush)FindResource(ready ? "Targem.SuccessText" : "Targem.TextMuted");
    }

    private static void Show(bool visible, params UIElement[] elements)
    {
        foreach (var el in elements) el.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string? NullIfBlank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private void ShowKeyToggle_Click(object sender, RoutedEventArgs e)
    {
        if (ShowKeyToggle.IsChecked == true)
        {
            KeyPlainBox.Text = KeyBox.Password;
            KeyBox.Visibility = Visibility.Collapsed;
            KeyPlainBox.Visibility = Visibility.Visible;
            ShowKeyToggle.Content = "הסתר";
        }
        else
        {
            KeyBox.Password = KeyPlainBox.Text;
            KeyPlainBox.Visibility = Visibility.Collapsed;
            KeyBox.Visibility = Visibility.Visible;
            ShowKeyToggle.Content = "הצג";
        }
    }

    private async void TestButton_Click(object sender, RoutedEventArgs e)
    {
        var cfg = BuildConfig();
        TestResultText.Visibility = Visibility.Visible;
        if (!Engine.IsConfigured(cfg))
        {
            SetResult(false, "צריך קודם למלא את השדות הנדרשים.");
            return;
        }

        TestButton.IsEnabled = false;
        TestResultText.Foreground = (Brush)FindResource("Targem.TextMuted");
        TestResultText.Text = "בודק…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var result = await Engine.TranslateAsync(["Hello, this is a short connection test."], null, "he", cfg, cts.Token);
            SetResult(true, $"✓ עובד. תוצאה: {result.Translations[0]}");
        }
        catch (EngineException ex)
        {
            SetResult(false, ex.Message);
        }
        catch (Exception ex)
        {
            Log.Error($"Engine test {Engine.Info.Id} failed", ex);
            SetResult(false, "הבדיקה נכשלה: " + ex.Message);
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }

    private void SetResult(bool ok, string text)
    {
        TestResultText.Text = text;
        TestResultText.Foreground = (Brush)FindResource(ok ? "Targem.SuccessText" : "Targem.ErrorText");
    }

    private void SignupButton_Click(object sender, RoutedEventArgs e)
    {
        if (Engine.Info.SignupUrl is { } url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Opening signup URL failed", ex); }
        }
    }
}
