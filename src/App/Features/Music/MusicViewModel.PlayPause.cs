using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using Koy.Core.Media;

namespace Koy.App.Features.Music;

public sealed partial class MusicViewModel
{
    private static readonly TimeSpan PauseConfirmationLimit = TimeSpan.FromSeconds(2);
    private readonly PlaybackButtonState _buttonState = new();
    private DispatcherTimer? _pauseTimeout;

    public bool IsWavePlaying => IsPlaying && !_playhead.IsHeld;
    public bool IsButtonPlaying => _buttonState.DisplayPlaying(IsPlaying);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayPause()
    {
        var version = _buttonState.Toggle(IsPlaying);
        OnPropertyChanged(nameof(IsButtonPlaying));
        if (IsPlaying)
        {
            if (IsButtonPlaying)
                ReleaseWavePause();
            else
            {
                _playhead.Hold(ClockNow);
                OnPropertyChanged(nameof(IsWavePlaying));
            }
        }

        // GSMTC çağrısı gerçek durum olayından önce dönebilir. Her tıklama kendi onay süresini başlatır.
        _pauseTimeout ??= new DispatcherTimer(PauseConfirmationLimit, DispatcherPriority.Normal, OnPauseTimeout, _dispatcher);
        _pauseTimeout.Stop();
        _pauseTimeout.Start();
        try
        {
            await _mediaService.PlayPauseAsync().WaitAsync(PauseConfirmationLimit);
        }
        catch (Exception ex)
        {
            if (!_disposed)
                ResetButtonFeedback(version);
            Koy.Core.Diagnostics.CrashLog.Write("Müzik oynatma komutu", ex);
        }
    }

    private void OnPauseTimeout(object? sender, EventArgs e) => ResetButtonFeedback();

    private void ResetButtonFeedback(long? version = null)
    {
        if (!_buttonState.Reset(version))
            return;

        _pauseTimeout?.Stop();
        OnPropertyChanged(nameof(IsButtonPlaying));
        if (IsPlaying)
            ReleaseWavePause();
    }

    private void ReleaseWavePause()
    {
        if (!_playhead.IsHeld)
            return;

        _playhead.Release();
        OnPropertyChanged(nameof(IsWavePlaying));
    }
}
