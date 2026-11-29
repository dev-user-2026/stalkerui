namespace StalkerUI;

/// <summary>
/// Gemeinsame Schnittstelle der Video-Backends (LibVLC: <see cref="VideoPlayer"/>, libmpv: <see cref="MpvPlayer"/>).
/// Das Bild zeigt je Backend ein eigenes Control (VideoView, <see cref="SoftwareVideoView"/>, <see cref="MpvVideoView"/>).
/// </summary>
public interface IVideoPlayer : IDisposable
{
    /// <summary>Wiedergabe fehlgeschlagen oder Stream abgebrochen (Hintergrundthread).</summary>
    event Action? Error;
    event Action? VideoStarted;

    /// <summary>Ton lief und wird nicht mehr ausgegeben (Hintergrundthread).</summary>
    event Action? AudioStalled;

    /// <summary>Lautstärke 0–100.</summary>
    int Volume { get; set; }

    bool Mute { get; set; }

    /// <param name="options">Backend-spezifische Optionen aus der Playlist (#EXTVLCOPT …); nicht jedes Backend wertet sie aus.</param>
    void Play(string url, IEnumerable<string>? options = null);

    void Stop();
}
