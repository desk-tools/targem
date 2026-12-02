using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using Targem.Core;
using static Targem.Interop.NativeMethods;

namespace Targem.Interop;

/// <summary>
/// Reads the selected text from the foreground app by simulating Ctrl+C,
/// then restores whatever was on the clipboard before. Must run on the UI (STA) thread.
/// </summary>
public static class SelectionCapture
{
    public static async Task<string?> CaptureAsync()
    {
        // RegisterHotKey swallows the letter key, so the foreground app sees Alt (or Win) pressed and
        // released alone - which activates its menu bar / key tips and eats our Ctrl+C. A key event
        // while Alt/Win is still down prevents that. Must run before any await.
        // vkE8 covers classic Win32 menus; XAML apps (Windows 11 Notepad) ignore it and F24/Shift,
        // but a Ctrl tap cancels their access-key mode (verified by experiment).
        if (IsDown(VK_MENU) || IsDown(VK_LWIN) || IsDown(VK_RWIN))
            Send([Key(VK_MASK, up: false), Key(VK_MASK, up: true), Key(VK_LCONTROL, up: false), Key(VK_LCONTROL, up: true)]);

        // The user is still holding the hotkey modifiers; Ctrl+C with Alt held would be Ctrl+Alt+C.
        await WaitForKeysReleasedAsync(TimeSpan.FromMilliseconds(600));

        var backup = ClipboardBackup.Take();
        uint before = GetClipboardSequenceNumber();
        SendCopy();

        var sw = Stopwatch.StartNew();
        while (GetClipboardSequenceNumber() == before && sw.ElapsedMilliseconds < 900)
            await Task.Delay(20);

        if (GetClipboardSequenceNumber() == before)
            return null; // nothing selected, or the app ignored Ctrl+C

        await Task.Delay(40); // let the source app finish writing all formats
        var text = ReadClipboardText();
        backup.Restore();
        return text;
    }

    public static string? ReadClipboardText()
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText() : null;
            }
            catch (COMException)
            {
                Thread.Sleep(30); // clipboard is momentarily locked by another process
            }
        }
        return null;
    }

    private static async Task WaitForKeysReleasedAsync(TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout && AnyModifierDown())
            await Task.Delay(15);
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static bool AnyModifierDown() =>
        IsDown(VK_CONTROL) || IsDown(VK_MENU) || IsDown(VK_SHIFT) || IsDown(VK_LWIN) || IsDown(VK_RWIN);

    private static void SendCopy()
    {
        var inputs = new List<INPUT>();
        // Release anything still held so the target sees a clean Ctrl+C.
        foreach (var vk in new[] { VK_MENU, VK_SHIFT, VK_LWIN, VK_RWIN, VK_CONTROL })
            if (IsDown(vk)) inputs.Add(Key(vk, up: true));

        inputs.Add(Key(VK_CONTROL, up: false));
        inputs.Add(Key(VK_C, up: false));
        inputs.Add(Key(VK_C, up: true));
        inputs.Add(Key(VK_CONTROL, up: true));

        Send(inputs.ToArray());
    }

    private static void Send(INPUT[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) != inputs.Length)
            Log.Error($"SendInput sent fewer events than requested (error {Marshal.GetLastWin32Error()}). Target window may be elevated.");
    }

    private static INPUT Key(int vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = (ushort)vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } },
    };

    /// <summary>Snapshot of all clipboard formats that can be read back.</summary>
    private sealed class ClipboardBackup
    {
        private readonly DataObject? _data;
        private readonly bool _failed;

        private ClipboardBackup(DataObject? data, bool failed = false)
        {
            _data = data;
            _failed = failed;
        }

        public static ClipboardBackup Take()
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    return TakeOnce();
                }
                catch (COMException)
                {
                    Thread.Sleep(30); // clipboard momentarily locked by another process
                }
                catch (Exception ex)
                {
                    Log.Error("Clipboard backup failed", ex);
                    break;
                }
            }
            // Could not read the old content: leave the clipboard alone afterwards rather than wipe it.
            return new ClipboardBackup(null, failed: true);
        }

        private static ClipboardBackup TakeOnce()
        {
            {
                var current = Clipboard.GetDataObject();
                if (current is null) return new ClipboardBackup(null);
                var copy = new DataObject();
                int count = 0;
                foreach (var format in current.GetFormats(false))
                {
                    try
                    {
                        var value = current.GetData(format, false);
                        if (value is null) continue;
                        copy.SetData(format, value, false);
                        count++;
                    }
                    catch
                    {
                        // Some formats (delay-rendered, metafiles) cannot be copied - skip them.
                    }
                }
                return new ClipboardBackup(count > 0 ? copy : null);
            }
        }

        public void Restore()
        {
            if (_failed) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    if (_data is null) Clipboard.Clear();
                    else Clipboard.SetDataObject(_data, copy: true);
                    return;
                }
                catch (COMException)
                {
                    Thread.Sleep(30);
                }
                catch (Exception ex)
                {
                    Log.Error("Clipboard restore failed", ex);
                    return;
                }
            }
        }
    }
}
