using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Controls;
using Avalonia.Threading;
using LibVLCSharp.Shared;

namespace StalkerUI;

/// <summary>
/// Zeigt das Bild eines LibVLC-<see cref="MediaPlayer"/> als normales Avalonia-Control (Frames per Callback in eine
/// <see cref="WriteableBitmap"/>). Anders als die native VideoView lässt sich die Oberfläche damit direkt
/// darüber zeichnen – nötig auf Android, wo es keine zweiten (Overlay-)Fenster gibt.
/// Kostet CPU (Umrechnen/Kopieren jedes Bildes), reicht aber für TV-Streams in SD/HD.
/// </summary>
public sealed class SoftwareVideoView : Control
{
    const uint ChromaRV32 = 0x32335652;          // "RV32" (BGRA, little-endian)

    readonly object _gate = new();
    readonly MediaPlayer.LibVLCVideoFormatCb _formatCb;
    readonly MediaPlayer.LibVLCVideoCleanupCb _cleanupCb;
    readonly MediaPlayer.LibVLCVideoLockCb _lockCb;
    readonly MediaPlayer.LibVLCVideoUnlockCb _unlockCb;
    readonly MediaPlayer.LibVLCVideoDisplayCb _displayCb;   // Delegates als Felder halten (GC!)

    volatile WriteableBitmap? _bitmap;           // wird beim Zeichnen ohne Sperre gelesen (die Sperre hält LibVLC während der Dekodierung)
    IntPtr _buffer;
    uint _width, _height, _pitch;
    int _invalidatePending;

    public SoftwareVideoView(MediaPlayer player)
    {
        IsHitTestVisible = false;
        _formatCb = OnFormat;
        _cleanupCb = OnCleanup;
        _lockCb = OnLock;
        _unlockCb = OnUnlock;
        _displayCb = OnDisplay;
        player.SetVideoFormatCallbacks(_formatCb, _cleanupCb);
        player.SetVideoCallbacks(_lockCb, _unlockCb, _displayCb);
    }

    uint OnFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        Marshal.WriteInt32(chroma, unchecked((int)ChromaRV32));
        uint pitch = ((width * 4) + 31) & ~31u;            // Zeilenlänge auf 32 Byte ausrichten (empfohlen von LibVLC)
        pitches = pitch;
        lines = height;

        lock (_gate)
        {
            FreeBuffer();
            _width = width;
            _height = height;
            _pitch = pitch;
            _buffer = Marshal.AllocHGlobal((nint)(pitch * height));
            _bitmap = new WriteableBitmap(new PixelSize((int)width, (int)height), new Vector(96, 96),
                                          PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }
        return 1;                                           // ein Puffer
    }

    void OnCleanup(ref IntPtr opaque)
    {
        lock (_gate) FreeBuffer();
    }

    void FreeBuffer()
    {
        if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
        _buffer = IntPtr.Zero;
    }

    IntPtr OnLock(IntPtr opaque, IntPtr planes)
    {
        Monitor.Enter(_gate);                               // bis OnUnlock: Puffer darf nicht freigegeben werden
        Marshal.WriteIntPtr(planes, _buffer);
        return IntPtr.Zero;
    }

    void OnUnlock(IntPtr opaque, IntPtr picture, IntPtr planes) => Monitor.Exit(_gate);

    unsafe void OnDisplay(IntPtr opaque, IntPtr picture)
    {
        lock (_gate)
        {
            if (_bitmap == null || _buffer == IntPtr.Zero) return;

            using (var fb = _bitmap.Lock())
            {
                int rowBytes = (int)Math.Min(_width * 4, (uint)fb.RowBytes);
                for (uint y = 0; y < _height; y++)
                    Buffer.MemoryCopy((byte*)_buffer + y * _pitch, (byte*)fb.Address + (long)y * fb.RowBytes, fb.RowBytes, rowBytes);
            }
        }

        if (Interlocked.Exchange(ref _invalidatePending, 1) == 0)
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _invalidatePending, 0);
                InvalidateVisual();
            }, DispatcherPriority.Render);
    }

    public override void Render(DrawingContext context)
    {
        var bmp = _bitmap;
        if (bmp == null || Bounds.Width < 1 || Bounds.Height < 1) return;

        var size = bmp.Size;
        double scale = Math.Min(Bounds.Width / size.Width, Bounds.Height / size.Height);   // Seitenverhältnis erhalten
        var dest = new Rect((Bounds.Width - size.Width * scale) / 2, (Bounds.Height - size.Height * scale) / 2,
                            size.Width * scale, size.Height * scale);
        context.DrawImage(bmp, new Rect(size), dest);
    }
}
