using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Targem.Core;
using Targem.Interop;
using Targem.UI;

namespace Targem;

public partial class App : Application
{
    private const string MutexName = @"Local\Targem.SingleInstance";
    private const string ShowEventName = @"Local\Targem.ShowSettings";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;
    private HotkeyManager? _hotkeys;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private TranslatorController? _controller;
    private AppSettings _settings = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out bool isFirst);
        if (!isFirst)
        {
            // Already running: ask the running instance to show its settings window.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { /* ignore */ }
            _mutex.Dispose();
            _mutex = null;
            Shutdown();
            return;
        }

        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("Unhandled exception", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("Unobserved task exception", a.Exception); a.SetObserved(); };

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => Dispatcher.BeginInvoke(OpenSettings), null, Timeout.Infinite, executeOnlyOnce: false);

        _settings = SettingsStore.Load();
        ThemeManager.Apply(_settings.Theme);
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        _controller = new TranslatorController(() => _settings, OpenSettings, Persist);
        _hotkeys = new HotkeyManager();
        HotkeyBox.CaptureStateChanged += capturing =>
        {
            if (capturing) _hotkeys.UnregisterAll();
            else RegisterHotkeys();
        };
        _tray = new TrayIcon(_controller.TranslateClipboard, OpenSettings, ExitApp);

        var problems = RegisterHotkeys();
        StartupManager.Apply(_settings.StartWithWindows);

        bool background = e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        if (problems.Count > 0)
        {
            _tray.ShowBalloon("תרגם: צריך לבחור קיצור אחר", string.Join(" ", problems), warning: true);
            OpenSettings();
        }
        else if (!_settings.FirstRunDone)
        {
            _tray.ShowBalloon("תרגם פועל ברקע", $"מסמנים טקסט בכל תוכנה ולוחצים {_settings.Hotkey}. ההגדרות נפתחות מהאייקון כאן.");
        }
        else if (!background)
        {
            _tray.ShowBalloon("תרגם פועל", $"מסמנים טקסט ולוחצים {_settings.Hotkey}.");
        }

        if (!_settings.FirstRunDone)
        {
            _settings.FirstRunDone = true;
            Persist();
        }
    }

    /// <summary>Registers hotkeys from current settings; returns user-facing problems.</summary>
    private List<string> RegisterHotkeys()
    {
        var problems = new List<string>();
        if (_hotkeys is null || _controller is null) return problems;
        _hotkeys.UnregisterAll();

        var main = Hotkey.Parse(_settings.Hotkey);
        if (main is null)
            problems.Add($"הקיצור \"{_settings.Hotkey}\" לא תקין.");
        else if (!_hotkeys.TryRegister(main, _controller.TranslateSelection))
            problems.Add($"הקיצור {main} כבר תפוס על ידי תוכנה אחרת.");

        if (!string.IsNullOrWhiteSpace(_settings.ClipboardHotkey))
        {
            var clip = Hotkey.Parse(_settings.ClipboardHotkey);
            if (clip is null)
                problems.Add($"הקיצור \"{_settings.ClipboardHotkey}\" לא תקין.");
            else if (!_hotkeys.TryRegister(clip, _controller.TranslateClipboard))
                problems.Add($"הקיצור {clip} כבר תפוס על ידי תוכנה אחרת.");
        }

        _tray?.SetTooltip(main is null ? "תרגם" : $"תרגם · {main}");
        return problems;
    }

    private IReadOnlyList<string> ApplySettings(AppSettings updated)
    {
        _settings = updated;
        SettingsStore.Save(_settings);
        ThemeManager.Apply(_settings.Theme);
        StartupManager.Apply(_settings.StartWithWindows);
        return RegisterHotkeys();
    }

    private void Persist()
    {
        try { SettingsStore.Save(_settings); }
        catch (Exception ex) { Log.Error("Saving settings failed", ex); }
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(() => _settings, ApplySettings);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            RegisterHotkeys(); // in case a HotkeyBox still had them suspended
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _settings.Theme == ThemePreference.System)
            Dispatcher.BeginInvoke(() => ThemeManager.Apply(_settings.Theme));
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI exception", e.Exception);
        e.Handled = true; // keep the background app alive
    }

    private void ExitApp()
    {
        Persist();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _showWait?.Unregister(null);
        _showEvent?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch { /* not owned */ }
            _mutex.Dispose();
        }
        base.OnExit(e);
    }
}
