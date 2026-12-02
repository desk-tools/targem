using Targem.Core;
using Targem.Interop;
using Targem.UI;

namespace Targem;

/// <summary>Runs translations and drives the popup. All members run on the UI thread.</summary>
public sealed class TranslatorController : IPopupHost
{
    private readonly Func<AppSettings> _settings;
    private readonly Action _openSettings;
    private readonly Action _persist;
    private readonly TranslationService _service;
    private TranslationPopup? _popup;
    private CancellationTokenSource? _cts;
    private int _requestId;
    private bool _busyCapturing;

    public TranslatorController(Func<AppSettings> settings, Action openSettings, Action persist)
    {
        _settings = settings;
        _openSettings = openSettings;
        _persist = persist;
        _service = new TranslationService(settings);
    }

    public AppSettings Settings => _settings();

    /// <summary>Hotkey: copy the current selection from the foreground app and translate it.</summary>
    public async void TranslateSelection()
    {
        // Our own popup has focus: the injected Ctrl+C would copy the previous translation.
        if (_busyCapturing || _popup is { IsActive: true }) return;
        _busyCapturing = true;
        try
        {
            var anchor = WindowPlacement.CursorPosition();
            string? text;
            try { text = await SelectionCapture.CaptureAsync(); }
            finally { _busyCapturing = false; } // only the capture is exclusive, not the network call

            if (string.IsNullOrWhiteSpace(text))
            {
                CancelPending();
                var popup = EnsurePopup();
                popup.BeginNew("");
                popup.ShowAt(anchor, reposition: !popup.IsPinned);
                popup.ShowError(
                    "לא זוהה טקסט מסומן. מסמנים טקסט ולוחצים שוב על הקיצור, או מתרגמים את מה שכבר נמצא בלוח.\n"
                    + "אם התוכנה רצה כמנהל (Administrator), Windows לא מאפשר להעתיק ממנה. במקרה כזה מעתיקים ידנית ובוחרים 'תרגם את תוכן הלוח'.",
                    offerClipboard: true);
                return;
            }
            await StartAsync(text, null, null, anchor, isNew: true);
        }
        catch (Exception ex)
        {
            Log.Error("TranslateSelection failed", ex);
        }
    }

    /// <summary>Cancels the in-flight request so its late result cannot overwrite what is shown now.</summary>
    private void CancelPending()
    {
        _cts?.Cancel();
        _requestId++;
    }

    /// <summary>Translate whatever text is on the clipboard (tray menu / optional hotkey / popup button).</summary>
    public async void TranslateClipboard()
    {
        try
        {
            var text = SelectionCapture.ReadClipboardText();
            var keepPosition = _popup is { IsVisible: true };
            var anchor = WindowPlacement.CursorPosition();
            if (string.IsNullOrWhiteSpace(text))
            {
                CancelPending();
                var popup = EnsurePopup();
                popup.BeginNew("");
                popup.ShowAt(anchor, reposition: !keepPosition);
                popup.ShowError("אין טקסט בלוח.", offerClipboard: false);
                return;
            }
            await StartAsync(text, null, null, keepPosition ? null : anchor, isNew: true);
        }
        catch (Exception ex)
        {
            Log.Error("TranslateClipboard failed", ex);
        }
    }

    public void Retranslate(string text, string? engineId, string? target) =>
        _ = StartAsync(text, engineId, target, null, isNew: false);

    public void OpenSettings()
    {
        _popup?.HidePopup();
        _openSettings();
    }

    public void PopupHidden()
    {
        _cts?.Cancel();
        _persist(); // font size / width may have changed in the popup
    }

    private async Task StartAsync(string text, string? engineId, string? target, (int X, int Y)? anchor, bool isNew)
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        int id = ++_requestId;

        var popup = EnsurePopup();
        if (isNew) popup.BeginNew(text);
        popup.ShowLoading(text);
        if (anchor is { } a) popup.ShowAt(a, reposition: !popup.IsPinned);
        else if (!popup.IsVisible) popup.ShowAt(WindowPlacement.CursorPosition(), reposition: true);

        try
        {
            var outcome = await _service.TranslateAsync(new TranslationRequest(text, engineId, target), cts.Token);
            if (id == _requestId) popup.ShowResult(outcome);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // superseded by a newer request or the popup was closed
        }
        catch (TranslationException ex)
        {
            if (id == _requestId) popup.ShowError(ex.Message, offerClipboard: false);
        }
        catch (Exception ex)
        {
            Log.Error("Translation failed unexpectedly", ex);
            if (id == _requestId) popup.ShowError("אירעה שגיאה לא צפויה. הפרטים נשמרו בקובץ היומן.", offerClipboard: false);
        }
    }

    private TranslationPopup EnsurePopup() => _popup ??= new TranslationPopup(this);
}
