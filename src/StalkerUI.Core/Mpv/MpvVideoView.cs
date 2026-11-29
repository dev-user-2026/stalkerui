using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;

namespace StalkerUI;

/// <summary>
/// Zeigt das Bild eines <see cref="MpvPlayer"/>: libmpv rendert per OpenGL in das Framebuffer-Objekt dieses Controls.
/// Es ist ein normales Avalonia-Control (kein natives Fenster), die Oberfläche kann also direkt darüber liegen.
/// </summary>
public sealed class MpvVideoView : OpenGlControlBase
{
    readonly MpvPlayer _player;
    int _framePending;

    public MpvVideoView(MpvPlayer player)
    {
        _player = player;
        IsHitTestVisible = false;
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        try { _player.CreateRenderContext(gl.GetProcAddress, OnMpvUpdate); }
        catch (Exception ex) { AppLog.Write(ex); }
    }

    protected override void OnOpenGlDeinit(GlInterface gl) => _player.DestroyRenderContext();

    // mpv meldet ein neues Bild (beliebiger Thread): ein Neuzeichnen anfordern, mehrere Meldungen zusammenfassen
    void OnMpvUpdate()
    {
        if (Interlocked.Exchange(ref _framePending, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _framePending, 0);
            RequestNextFrameRendering();
        }, DispatcherPriority.Render);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        int w = Math.Max(1, (int)(Bounds.Width * scale));
        int h = Math.Max(1, (int)(Bounds.Height * scale));
        _player.Render(fb, w, h);
    }
}
