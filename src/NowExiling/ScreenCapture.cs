using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>
/// Nimmt das Fenster im Vordergrund genau einmal auf. Grinding Gear Games erlaubt das nur einmal je
/// Tastendruck; nicht aus einem Timer oder einer Schleife aufrufen.
/// </summary>
public static class ScreenCapture
{
    public static (Bitmap Image, Rectangle Bounds)? TakeForegroundWindow()
    {
        var window = GetForegroundWindow();
        var origin = new Point();
        if (!GetClientRect(window, out var area) || !ClientToScreen(window, ref origin)) return null;
        if (area.Right < 1 || area.Bottom < 1) return null;
        var bitmap = new Bitmap(area.Right, area.Bottom, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bitmap);
        g.CopyFromScreen(origin, Point.Empty, bitmap.Size);
        return (bitmap, new Rectangle(origin, bitmap.Size));
    }

    public static PixelImage ToPixels(Bitmap bitmap)
    {
        var pixels = new int[bitmap.Width * bitmap.Height];
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        return new(bitmap.Width, bitmap.Height, pixels);
    }

    /// <summary>Im exklusiven Vollbild liefert Windows ein schwarzes Bild.</summary>
    public static bool IsBlack(PixelImage image) => image.Pixels.All(p => (p & 0xFFFFFF) == 0);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
}
