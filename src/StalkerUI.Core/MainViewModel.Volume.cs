namespace StalkerUI;

public sealed partial class MainViewModel
{
    const int StartVolume = 50;   // Startlautstärke des lokalen Players

    /// <summary>Beim Verbinden: lokale Lautstärke des Players (Start: <see cref="StartVolume"/>).</summary>
    void InitVolume()
    {
        int vol = _settings.LastVolume >= 0 ? Math.Clamp(_settings.LastVolume, 0, 100) : StartVolume;
        Volume = vol;
        IsMuted = false;
        if (_video == null) return;
        _video.Volume = vol;
        _video.Mute = false;
    }

    void ChangeVolume(int delta)
    {
        if (IsMuted) _ = MuteAsync();
        Volume = Math.Clamp(Volume + delta, 0, 100);
        _settings.LastVolume = Volume;
        _settings.Save();
        ShowVolume();
        if (_video != null) _video.Volume = Volume;
    }

    Task MuteAsync()
    {
        if (_api == null) return Task.CompletedTask;
        IsMuted = !IsMuted;
        ShowVolume();
        if (_video != null) _video.Mute = IsMuted;
        return Task.CompletedTask;
    }

    void ShowVolume()
    {
        VolumeVisible = true;
        _volTimer.Stop();
        _volTimer.Start();
    }
}
