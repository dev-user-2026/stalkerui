using System.Globalization;
using System.Runtime.InteropServices;

namespace StalkerUI;

/// <summary>
/// libmpv als Video-Backend (Prototyp, Desktop). Die C-Bibliothek wird per P/Invoke angesprochen; das Bild rendert
/// <see cref="MpvVideoView"/> über die OpenGL-Render-API von libmpv in ein Avalonia-Control.
///
/// Benötigt die native Bibliothek: Windows <c>libmpv-2.dll</c> (neben der Programmdatei), Linux Paket <c>libmpv2</c>
/// bzw. <c>libmpv1</c>, macOS <c>brew install mpv</c>.
/// </summary>
public sealed unsafe class MpvPlayer : IVideoPlayer
{
    const string Lib = "mpv";

    // ───────────── Native ─────────────
    [DllImport(Lib)] static extern IntPtr mpv_create();
    [DllImport(Lib)] static extern int mpv_initialize(IntPtr ctx);
    [DllImport(Lib)] static extern void mpv_terminate_destroy(IntPtr ctx);
    [DllImport(Lib)] static extern void mpv_wakeup(IntPtr ctx);
    [DllImport(Lib)] static extern IntPtr mpv_error_string(int error);
    [DllImport(Lib)] static extern void mpv_free(IntPtr data);
    [DllImport(Lib)] static extern IntPtr mpv_wait_event(IntPtr ctx, double timeout);
    [DllImport(Lib)] static extern int mpv_command(IntPtr ctx, IntPtr* args);
    [DllImport(Lib)] static extern int mpv_set_option_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Lib)] static extern int mpv_set_property_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Lib)] static extern IntPtr mpv_get_property_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Lib)] static extern int mpv_render_context_create(out IntPtr res, IntPtr mpv, MpvRenderParam* parameters);
    [DllImport(Lib)] static extern int mpv_render_context_render(IntPtr ctx, MpvRenderParam* parameters);
    [DllImport(Lib)] static extern void mpv_render_context_set_update_callback(IntPtr ctx, UpdateCb callback, IntPtr callbackCtx);
    [DllImport(Lib)] static extern void mpv_render_context_free(IntPtr ctx);

    [DllImport("libc", EntryPoint = "setlocale")] static extern IntPtr setlocale(int category, [MarshalAs(UnmanagedType.LPStr)] string locale);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void UpdateCb(IntPtr ctx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr GetProcAddressCb(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name);

    [StructLayout(LayoutKind.Sequential)] struct MpvRenderParam { public int Type; public IntPtr Data; }
    [StructLayout(LayoutKind.Sequential)] struct MpvOpenGlInitParams { public IntPtr GetProcAddress; public IntPtr Ctx; }
    [StructLayout(LayoutKind.Sequential)] struct MpvOpenGlFbo { public int Fbo; public int Width; public int Height; public int InternalFormat; }
    [StructLayout(LayoutKind.Sequential)] struct MpvEvent { public int EventId; public int Error; public ulong ReplyUserdata; public IntPtr Data; }

    const int ParamApiType = 1, ParamOpenGlInit = 2, ParamOpenGlFbo = 3, ParamFlipY = 4;
    const int EventShutdown = 1, EventEndFile = 7, EventFileLoaded = 8;
    const int EndFileEof = 0, EndFileError = 4;

    static MpvPlayer()
    {
        NativeLibrary.SetDllImportResolver(typeof(MpvPlayer).Assembly, ResolveLibrary);
    }

    static IntPtr ResolveLibrary(string name, System.Reflection.Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (name != Lib) return IntPtr.Zero;
        string[] candidates =
            OperatingSystem.IsWindows() ? new[] { "libmpv-2.dll", "mpv-2.dll", "libmpv.dll", "mpv-1.dll" }
            : OperatingSystem.IsMacOS() ? new[] { "libmpv.2.dylib", "libmpv.dylib", "/opt/homebrew/lib/libmpv.dylib", "/usr/local/lib/libmpv.dylib" }
            : new[] { "libmpv.so.2", "libmpv.so.1", "libmpv.so" };
        foreach (var c in candidates)
            if (NativeLibrary.TryLoad(c, assembly, searchPath, out var handle)) return handle;
        return IntPtr.Zero;   // -> DllNotFoundException mit Hinweis
    }

    // ───────────── Zustand ─────────────
    IntPtr _handle;
    IntPtr _renderCtx;
    readonly object _renderLock = new();
    UpdateCb? _updateCb;
    GetProcAddressCb? _getProcCb;
    readonly Thread _eventThread;
    readonly System.Threading.Timer _watch;
    volatile bool _disposed;

    int _volume = 50;
    bool _mute;

    public event Action? Error;
    public event Action? VideoStarted;
    void NotifyVideoStarted() => VideoStarted?.Invoke();
    public event Action? AudioStalled;

    public MpvPlayer()
    {
        // libmpv verlangt die Zahlenformatierung „C“; .NET übernimmt unter Linux/macOS die Locale des Systems
        try
        {
            if (OperatingSystem.IsLinux()) setlocale(1, "C");        // LC_NUMERIC (glibc)
            else if (OperatingSystem.IsMacOS()) setlocale(4, "C");   // LC_NUMERIC (macOS)
        }
        catch { /* ohne libc-Zugriff weiter */ }

        _handle = mpv_create();
        if (_handle == IntPtr.Zero) throw new InvalidOperationException("mpv_create fehlgeschlagen");

        // Fest für die App: keine Konfigurationsdateien, keine eigene Bedienung/Anzeige
        foreach (var (k, v) in new[]
        {
            ("config", "no"), ("terminal", "no"), ("idle", "yes"), ("keep-open", "no"),
            ("input-default-bindings", "no"), ("input-vo-keyboard", "no"), ("osc", "no"), ("osd-level", "0"),
            ("ytdl", "no"), ("audio-display", "no"),
            ("vo", "libmpv"),                // Bild über die Render-API (MpvVideoView)
            // Hardware-Dekodierung mit Rückkopie in den Arbeitsspeicher: nur so lässt sich ein Filter (Deinterlacing) einsetzen
            ("hwdec", "auto-copy-safe"),
            // Zeilenversatz/Kammartefakte bei Halbbildern (1080i, SD-Sender): als interlaced markierte Bilder entschachteln,
            // mode=1 = ein Vollbild je Halbbild (flüssige Bewegung wie bei LibVLC)
            ("vf", "yadif=mode=1:deint=interlaced"),
            ("cache", "yes"), ("cache-secs", "10"), ("network-timeout", "10"),
            ("audio-client-name", "StalkerUI"),
        })
            mpv_set_option_string(_handle, k, v);

        int rc = mpv_initialize(_handle);
        if (rc < 0)
        {
            var msg = ErrorText(rc);
            mpv_terminate_destroy(_handle);
            _handle = IntPtr.Zero;
            throw new InvalidOperationException($"mpv_initialize: {msg}");
        }

        _eventThread = new Thread(EventLoop) { IsBackground = true, Name = "mpv-events" };
        _eventThread.Start();
        _watch = new System.Threading.Timer(_ => CheckAudio(), null, 4000, 4000);
    }

    static string ErrorText(int rc) => Marshal.PtrToStringUTF8(mpv_error_string(rc)) ?? rc.ToString(CultureInfo.InvariantCulture);

    // ───────────── IVideoPlayer ─────────────
    public int Volume
    {
        get => _volume;
        set { _volume = Math.Clamp(value, 0, 100); ApplyAudio(); }
    }

    public bool Mute
    {
        get => _mute;
        set { _mute = value; ApplyAudio(); }
    }

    void ApplyAudio()
    {
        if (_handle == IntPtr.Zero) return;
        try
        {
            mpv_set_property_string(_handle, "volume", _volume.ToString(CultureInfo.InvariantCulture));
            mpv_set_property_string(_handle, "mute", _mute ? "yes" : "no");
        }
        catch { /* Player wird gerade beendet */ }
    }

    /// <summary>Die Playlist-Optionen sind LibVLC-spezifisch und werden hier nicht ausgewertet.</summary>
    public void Play(string url, IEnumerable<string>? options = null) => Command("loadfile", url, "replace");

    public void Stop() => Command("stop");

    int Command(params string[] args)
    {
        if (_handle == IntPtr.Zero) return -1;
        var ptrs = stackalloc IntPtr[args.Length + 1];
        for (int i = 0; i < args.Length; i++) ptrs[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
        ptrs[args.Length] = IntPtr.Zero;
        try { return mpv_command(_handle, ptrs); }
        finally { for (int i = 0; i < args.Length; i++) Marshal.FreeCoTaskMem(ptrs[i]); }
    }

    string? GetString(string name)
    {
        if (_handle == IntPtr.Zero) return null;
        var p = mpv_get_property_string(_handle, name);
        if (p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUTF8(p); }
        finally { mpv_free(p); }
    }

    // ───────────── Ereignisse ─────────────
    void EventLoop()
    {
        while (!_disposed)
        {
            var h = _handle;
            if (h == IntPtr.Zero) return;
            var ev = (MpvEvent*)mpv_wait_event(h, 0.5);
            if (ev == null || ev->EventId == 0) continue;

            switch (ev->EventId)
            {
                case EventShutdown:
                    return;
                case EventFileLoaded:
                    ApplyAudio();            // mpv übernimmt vor dem Laden gesetzte Werte nicht immer
                    ResetWatch();
                    break;
                case EventEndFile:
                    // Bei einem Live-Stream ist auch ein reguläres Ende (EOF) ein Abbruch; „stop“/Ersetzen (STOP) nicht
                    int reason = *(int*)ev->Data;
                    if (reason == EndFileError || reason == EndFileEof) Error?.Invoke();
                    break;
            }
        }
    }

    // ───────────── Render-API (von MpvVideoView, GL-Thread) ─────────────
    public void CreateRenderContext(Func<string, IntPtr> getProcAddress, Action onUpdate)
    {
        lock (_renderLock)
        {
            if (_renderCtx != IntPtr.Zero || _handle == IntPtr.Zero) return;

            _getProcCb = (_, name) => getProcAddress(name);
            var init = new MpvOpenGlInitParams { GetProcAddress = Marshal.GetFunctionPointerForDelegate(_getProcCb), Ctx = IntPtr.Zero };
            var api = Marshal.StringToCoTaskMemUTF8("opengl");
            try
            {
                var ps = stackalloc MpvRenderParam[3];
                ps[0] = new MpvRenderParam { Type = ParamApiType, Data = api };
                ps[1] = new MpvRenderParam { Type = ParamOpenGlInit, Data = (IntPtr)(&init) };
                ps[2] = default;
                int rc = mpv_render_context_create(out var ctx, _handle, ps);
                if (rc < 0) throw new InvalidOperationException($"mpv_render_context_create: {ErrorText(rc)}");
                _renderCtx = ctx;
            }
            finally { Marshal.FreeCoTaskMem(api); }

            _updateCb = _ => onUpdate();
            mpv_render_context_set_update_callback(_renderCtx, _updateCb, IntPtr.Zero);
        }
    }

    public void Render(int fbo, int width, int height)
    {
        lock (_renderLock)
        {
            if (_renderCtx == IntPtr.Zero) return;
            var target = new MpvOpenGlFbo { Fbo = fbo, Width = width, Height = height, InternalFormat = 0 };
            int flipY = 1;                      // Avalonias Framebuffer hat den Ursprung unten links
            var ps = stackalloc MpvRenderParam[3];
            ps[0] = new MpvRenderParam { Type = ParamOpenGlFbo, Data = (IntPtr)(&target) };
            ps[1] = new MpvRenderParam { Type = ParamFlipY, Data = (IntPtr)(&flipY) };
            ps[2] = default;
            mpv_render_context_render(_renderCtx, ps);
        }
    }

    public void DestroyRenderContext()
    {
        lock (_renderLock)
        {
            if (_renderCtx == IntPtr.Zero) return;
            mpv_render_context_set_update_callback(_renderCtx, null!, IntPtr.Zero);
            mpv_render_context_free(_renderCtx);
            _renderCtx = IntPtr.Zero;
        }
    }

    // ───────────── Wächter: Ton lief, wird aber nicht mehr ausgegeben ─────────────
    double _lastPts = double.NaN;
    int _stalledChecks;
    bool _audioSeen;
    DateTime _lastStallEvent = DateTime.MinValue;

    void ResetWatch()
    {
        _lastPts = double.NaN;
        _stalledChecks = 0;
        _audioSeen = false;
    }

    /// <summary>
    /// Alle 4 s: Läuft die Wiedergabe (kein Puffern/Pause), ändert sich aber die Audio-Zeit (<c>audio-pts</c>) nicht mehr,
    /// obwohl sie sich vorher bewegt hat, ist die Audioausgabe ausgefallen. Nach zwei Prüfungen in Folge
    /// (ca. 8 s) wird <see cref="AudioStalled"/> ausgelöst, höchstens alle 30 s.
    /// </summary>
    void CheckAudio()
    {
        try
        {
            if (_handle == IntPtr.Zero || _mute || _volume == 0 ||
                GetString("idle-active") != "no" || GetString("core-idle") != "no" || GetString("paused-for-cache") != "no")
            { ResetWatch(); return; }

            if (!double.TryParse(GetString("audio-pts"), NumberStyles.Float, CultureInfo.InvariantCulture, out var pts))
            { _lastPts = double.NaN; return; }                 // keine Audiospur

            if (!double.IsNaN(_lastPts))
            {
                if (pts > _lastPts + 0.01) { _audioSeen = true; _stalledChecks = 0; }
                else if (_audioSeen && ++_stalledChecks >= 2 && DateTime.Now - _lastStallEvent > TimeSpan.FromSeconds(30))
                {
                    _lastStallEvent = DateTime.Now;
                    _stalledChecks = 0;
                    AudioStalled?.Invoke();
                }
            }
            _lastPts = pts;
        }
        catch { /* Player im Umbau */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watch.Dispose();
        var h = _handle;
        if (h == IntPtr.Zero) return;

        DestroyRenderContext();          // muss vor dem Player freigegeben werden
        mpv_wakeup(h);
        _eventThread.Join(1000);
        _handle = IntPtr.Zero;
        mpv_terminate_destroy(h);
    }
}
