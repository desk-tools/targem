using System.Windows.Interop;

namespace Targem.Interop;

/// <summary>Registers system-wide hotkeys on a hidden message-only window.</summary>
public sealed class HotkeyManager : IDisposable
{
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = new();
    private int _nextId = 0x5100;

    public HotkeyManager()
    {
        var p = new HwndSourceParameters("TargemHotkeys")
        {
            ParentWindow = HWND_MESSAGE,
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    public bool TryRegister(Hotkey hotkey, Action handler)
    {
        int id = _nextId++;
        if (!NativeMethods.RegisterHotKey(_source.Handle, id, hotkey.NativeModifiers | NativeMethods.MOD_NOREPEAT, hotkey.VirtualKey))
            return false;
        _handlers[id] = handler;
        return true;
    }

    public void UnregisterAll()
    {
        foreach (var id in _handlers.Keys) NativeMethods.UnregisterHotKey(_source.Handle, id);
        _handlers.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && _handlers.TryGetValue(wParam.ToInt32(), out var handler))
        {
            handled = true;
            handler();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
