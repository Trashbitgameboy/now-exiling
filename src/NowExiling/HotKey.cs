using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>Systemweites Tastenkürzel mit Strg.</summary>
public sealed class HotKey : NativeWindow, IDisposable
{
    private const int WmHotKey = 0x0312;
    private const uint ModControl = 0x0002, ModNoRepeat = 0x4000;

    private readonly Keys _key;
    private bool _active;

    public event Action? Pressed;

    public HotKey(Keys key)
    {
        _key = key;
        CreateHandle(new CreateParams());
    }

    public static string Name(Keys key) => $"Strg+{key}";

    /// <summary>Liefert false, wenn ein anderes Programm das Kürzel schon belegt.</summary>
    public bool SetActive(bool active)
    {
        if (active == _active) return true;
        if (!active) UnregisterHotKey(Handle, 1);
        else if (!RegisterHotKey(Handle, 1, ModControl | ModNoRepeat, (uint)_key)) return false;
        _active = active;
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotKey) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        SetActive(false);
        DestroyHandle();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
