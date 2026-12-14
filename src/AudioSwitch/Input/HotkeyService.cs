using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace AudioSwitch.Input;

internal static class HotkeyDescriptor
{
    public const uint DefaultModifiers = 0x0001 | 0x0002;
    public const uint DefaultVirtualKey = 0x7B;

    public static bool IsModifier(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or
        Key.LWin or Key.RWin or
        Key.System;

    public static bool IsValid(uint modifiers, uint virtualKey)
    {
        if (virtualKey is 0 or >= 0xFE)
            return false;
        if (modifiers != 0)
            return true;
        return virtualKey is >= 0x70 and <= 0x87;
    }

    public static uint ModifiersFromKeyboard()
    {
        uint modifiers = 0;
        var current = Keyboard.Modifiers;
        if (current.HasFlag(ModifierKeys.Control)) modifiers |= 0x0002;
        if (current.HasFlag(ModifierKeys.Alt)) modifiers |= 0x0001;
        if (current.HasFlag(ModifierKeys.Shift)) modifiers |= 0x0004;
        if (current.HasFlag(ModifierKeys.Windows)) modifiers |= 0x0008;
        return modifiers;
    }

    public static string Format(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>(4);
        if ((modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((modifiers & 0x0004) != 0) parts.Add("Shift");
        if ((modifiers & 0x0008) != 0) parts.Add("Win");
        parts.Add(KeyLabel(virtualKey));
        return string.Join(" + ", parts);
    }

    private static string KeyLabel(uint virtualKey)
    {
        if (virtualKey is >= 0x70 and <= 0x87)
            return "F" + (virtualKey - 0x6F);

        var key = KeyInterop.KeyFromVirtualKey((int)virtualKey);
        return key switch
        {
            Key.Oem3 => "`",
            Key.OemMinus => "-",
            Key.OemPlus => "=",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.Oem1 => ";",
            Key.Oem2 => "/",
            Key.Oem4 => "[",
            Key.Oem5 => "\\",
            Key.Oem6 => "]",
            Key.Oem7 => "'",
            Key.Space => "Space",
            Key.Next => "Page Down",
            Key.Prior => "Page Up",
            Key.Snapshot => "Print Screen",
            Key.Capital => "Caps Lock",
            Key.Return => "Enter",
            Key.Back => "Backspace",
            Key.Escape => "Esc",
            Key.Tab => "Tab",
            Key.Delete => "Delete",
            Key.Insert => "Insert",
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.NumPad0 => "Num 0",
            Key.NumPad1 => "Num 1",
            Key.NumPad2 => "Num 2",
            Key.NumPad3 => "Num 3",
            Key.NumPad4 => "Num 4",
            Key.NumPad5 => "Num 5",
            Key.NumPad6 => "Num 6",
            Key.NumPad7 => "Num 7",
            Key.NumPad8 => "Num 8",
            Key.NumPad9 => "Num 9",
            Key.None => "Key " + virtualKey,
            _ => key.ToString()
        };
    }
}

internal sealed class HotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNorepeat = 0x4000;
    private const int HotkeyId = 1;

    private HwndSource? _source;
    private bool _registered;
    private uint _modifiers;
    private uint _virtualKey;
    private bool _hasCurrent;

    public event Action? Pressed;

    public bool TryRegister(uint modifiers, uint virtualKey)
    {
        EnsureWindow();
        Unregister();
        if (!Register(_source!.Handle, modifiers, virtualKey))
        {
            if (_hasCurrent)
                _registered = Register(_source.Handle, _modifiers, _virtualKey);
            return false;
        }

        _modifiers = modifiers;
        _virtualKey = virtualKey;
        _hasCurrent = true;
        _registered = true;
        return true;
    }

    public void Dispose()
    {
        Unregister();
        _source?.Dispose();
        _source = null;
    }

    private void EnsureWindow()
    {
        if (_source is not null)
            return;

        var parameters = new HwndSourceParameters("AudioSwitch.Hotkey")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = 0x00000080 | 0x08000000
        };
        _source = new HwndSource(parameters);
        _source.AddHook(Hook);
    }

    private void Unregister()
    {
        if (_source is null || !_registered)
            return;
        UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }

        return IntPtr.Zero;
    }

    private static bool Register(IntPtr hwnd, uint modifiers, uint virtualKey) =>
        RegisterHotKey(hwnd, HotkeyId, modifiers | ModNorepeat, virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
