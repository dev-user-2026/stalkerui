using LibVLCSharp.Shared;

namespace StalkerUI;

/// <summary>Kapselt LibVLC: spielt den vom Portal gelieferten Stream (create_link).</summary>
public sealed class VideoPlayer : IVideoPlayer
{
    readonly LibVLC _libVlc;

    public MediaPlayer MediaPlayer { get; }

    /// <summary>Wird auf einem Hintergrundthread ausgelöst, wenn die Wiedergabe fehlschlägt.</summary>
    public event Action? Error;
    public event Action? VideoStarted;

    /// <summary>Wird ausgelöst, wenn der Ton eine Zeit lang lief und dann nicht mehr ausgegeben wird (Hintergrundthread).</summary>
    public event Action? AudioStalled;

    /// <param name="audioOutput">Nur Android: "opensles" oder "audiotrack" erzwingt die Audioausgabe; leer = Standard.</param>
    public VideoPlayer(string? audioOutput = null)
    {
        Core.Initialize();   // wirft, wenn LibVLC nicht gefunden wird
        var options = new List<string> { "--network-caching=1200", "--no-osd", "--no-video-title-show",
                                         "--no-mouse-events", "--no-keyboard-events", "--stereo-mode=1" };
        if (OperatingSystem.IsAndroid() && audioOutput is "opensles" or "audiotrack")
            options.Add("--aout=" + audioOutput);
        _libVlc = new LibVLC(options.ToArray());
        MediaPlayer = new MediaPlayer(_libVlc)
        {
            EnableMouseInput = false,   // Eingaben gehören der Oberfläche, nicht dem Videofenster
            EnableKeyInput = false,
        };
        
        MediaPlayer.EncounteredError += (_, _) => Error?.Invoke();
        MediaPlayer.Playing += (_, _) => { ApplyAudio(); ResetWatch(); };
        MediaPlayer.Vout += (_, args) => { if (args.Count > 0) { ApplyAudio(); EnsureAudioTrack(); MediaPlayer.SetDeinterlace("linear"); VideoStarted?.Invoke(); } };
        _watch = new System.Threading.Timer(_ => CheckAudio(), null, 2000, 2000);
    }

    public void Play(string url, IEnumerable<string>? options = null)
    {
        using var media = new Media(_libVlc, url, FromType.FromLocation);
        if (options != null)
            foreach (var o in options) media.AddOption(":" + o);   // z. B. #EXTVLCOPT:http-reconnect=true
        MediaPlayer.Play(media);
    }

    public void Stop() => MediaPlayer.Stop();

    int _volume = 50;
    bool _mute;

    /// <summary>
    /// Lautstärke 0–100. Stumm wird zusätzlich über Lautstärke 0 umgesetzt, weil LibVLCs Mute-Flag je nach
    /// Plattform/Audioausgabe wirkungslos bleiben kann. Der Zustand wird bei jedem Wiedergabestart erneut gesetzt
    /// (LibVLC übernimmt Werte, die vor dem Start gesetzt wurden, nicht zuverlässig).
    /// </summary>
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

    void EnsureAudioTrack(bool tryNext = false)
    {
        try
        {
            var tracks = MediaPlayer.AudioTrackDescription;
            if (tracks == null || tracks.Length == 0) return;
            var valid = tracks.Where(t => t.Id > 0).ToArray();
            if (valid.Length == 0) return;

            int cur = MediaPlayer.AudioTrack;
            if (!tryNext)
            {
                if (!valid.Any(t => t.Id == cur))
                    MediaPlayer.SetAudioTrack(valid.First().Id);
            }
            else if (valid.Length > 1)
            {
                int idx = Array.FindIndex(valid, t => t.Id == cur);
                int nextIdx = (idx + 1) % valid.Length;
                if (valid[nextIdx].Id != cur)
                    MediaPlayer.SetAudioTrack(valid[nextIdx].Id);
            }
        }
        catch { }
    }
    void ApplyAudio()
    {
        try
        {
            MediaPlayer.Volume = _mute ? 0 : _volume;
            MediaPlayer.Mute = _mute;
        }
        catch { /* Player noch nicht bereit – beim Start (Playing) wird erneut gesetzt */ }
    }

    // ───────────── Wächter: Ton lief, wird aber nicht mehr ausgegeben ─────────────
    readonly System.Threading.Timer _watch;
    int _lastPlayed = -1, _lastRead = -1, _lastDecodedVideo = -1, _stalledChecks, _freezeChecks, _bufferChecks;
    bool _audioSeen;
    DateTime _lastStallEvent = DateTime.MinValue;

    void ResetWatch()
    {
        _lastPlayed = _lastRead = _lastDecodedVideo = -1;
        _stalledChecks = 0; _freezeChecks = 0; _bufferChecks = 0;
        _audioSeen = false;
    }

    /// <summary>
    /// Alle 4 s: Der Stream liefert Daten (gelesene Bytes steigen), aber die Zahl der abgespielten Audiopuffer steigt
    /// nicht mehr, obwohl vorher Ton lief → Audioausgabe ist ausgefallen. Nach zwei solchen Prüfungen in Folge
    /// (ca. 8 s) wird <see cref="AudioStalled"/> ausgelöst, höchstens alle 30 s.
    /// </summary>
    void CheckAudio()
    {
        try
        {
            var state = MediaPlayer.State;
            if (state == VLCState.Buffering)
            {
                if (++_bufferChecks >= 3)
                {
                    _bufferChecks = 0;
                    ResetWatch();
                    Error?.Invoke();
                }
                return;
            }
            _bufferChecks = 0;

            if (state != VLCState.Playing) { ResetWatch(); return; }

            using var media = MediaPlayer.Media;
            if (media == null) return;
            var s = media.Statistics;

            // Standbild / Stream hängt (weder neue Videoframes noch neue Bytes über 4 Sekunden)
            bool videoFrozen = _lastDecodedVideo > 0 && s.DecodedVideo == _lastDecodedVideo;
            bool bytesFrozen = _lastRead > 0 && s.ReadBytes == _lastRead && s.DecodedVideo > 0;
            if (videoFrozen || bytesFrozen)
            {
                if (++_freezeChecks >= 2)
                {
                    ResetWatch();
                    Error?.Invoke();
                    return;
                }
            }
            else _freezeChecks = 0;

            if (!_mute && _volume > 0)
            {
                bool streamAlive = (_lastRead >= 0 && s.ReadBytes > _lastRead) || s.DecodedVideo > 15;
                bool audioPlayed = s.PlayedAudioBuffers > _lastPlayed && s.DecodedAudio > 0;
                if (audioPlayed && _lastPlayed >= 0) _audioSeen = true;

                if (streamAlive && !audioPlayed)
                {
                    _stalledChecks++;
                    if (!_audioSeen && _stalledChecks == 1)
                    {
                        EnsureAudioTrack(tryNext: true);
                    }
                    else if (_stalledChecks >= 2 && DateTime.Now - _lastStallEvent > TimeSpan.FromSeconds(8))
                    {
                        _lastStallEvent = DateTime.Now;
                        _stalledChecks = 0;
                        AudioStalled?.Invoke();
                    }
                }
                else _stalledChecks = 0;
            }
            else _stalledChecks = 0;

            _lastPlayed = s.PlayedAudioBuffers;
            _lastRead = s.ReadBytes;
            _lastDecodedVideo = s.DecodedVideo;
        }
        catch { /* Player gerade im Umbau – beim nächsten Durchlauf erneut */ }
    }

    public void Dispose()
    {
        _watch.Dispose();
        try { MediaPlayer.Stop(); } catch { }
        MediaPlayer.Dispose();
        _libVlc.Dispose();
    }
}
