using System.Runtime.InteropServices;
using Avalonia;

namespace StalkerUI;

/// <summary>
/// Liest unter X11 die echte Bildschirmposition des Fensterinhalts direkt vom X-Server.
/// Hintergrund: Avalonia kennt die Position des Hauptfensters unter X11 mit Fenstermanagern wie Muffin
/// (Cinnamon) oft erst nach dem ersten Verschieben; bis dahin liefert <c>PointToScreen</c> falsche Werte
/// und das Overlay erscheint am Desktop-Rand statt über dem Video.
/// </summary>
internal static class X11Native
{
    [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport("libX11.so.6")]
    static extern int XTranslateCoordinates(IntPtr display, IntPtr src, IntPtr dest, int srcX, int srcY,
                                            out int destX, out int destY, out IntPtr child);

    static IntPtr _display;      // eigene, dauerhaft geöffnete Verbindung (Fenster-IDs gelten verbindungsübergreifend)
    static bool _failed;

    /// <summary>Ursprung (links oben) des Fensterinhalts in Bildschirmkoordinaten.</summary>
    public static bool TryGetClientOrigin(IntPtr xid, out PixelPoint origin)
    {
        origin = default;
        if (_failed || !OperatingSystem.IsLinux() || xid == IntPtr.Zero) return false;

        try
        {
            if (_display == IntPtr.Zero) _display = XOpenDisplay(IntPtr.Zero);
            if (_display == IntPtr.Zero) { _failed = true; return false; }

            var root = XDefaultRootWindow(_display);
            if (XTranslateCoordinates(_display, xid, root, 0, 0, out var x, out var y, out _) == 0) return false;

            origin = new PixelPoint(x, y);
            return true;
        }
        catch (Exception)        // z. B. DllNotFoundException auf Systemen ohne libX11
        {
            _failed = true;
            return false;
        }
    }
}
