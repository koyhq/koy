namespace Koy.Core.Media;

/// <summary>Yalnız düğme simgesi son isteği gösterir. Ses ve çentik gerçek oynatıcıyı izler.</summary>
public sealed class PlaybackButtonState
{
    private bool? _requested;
    private long _version;

    public bool DisplayPlaying(bool playing) => _requested ?? playing;

    public long Toggle(bool playing)
    {
        _requested = !DisplayPlaying(playing);
        return ++_version;
    }

    // Hızlı ikinci tıklamada ilk komutun geç gelen onayı son isteği ezmesin.
    public bool Confirm(bool playing) => _requested == playing && Reset();

    public bool Reset(long? version = null)
    {
        if (_requested is null || (version.HasValue && version.Value != _version))
            return false;

        _requested = null;
        return true;
    }
}
