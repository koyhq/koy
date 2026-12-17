using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Koy.App.Features.Home;
using Koy.App.Features.Music;

namespace Koy.UiSnapshots;

// Düğmeye bağlı gerçek komut oynatıcıya hemen ulaşır. Durum olayı ise bir saniye sonra gelir.
internal sealed class MusicPauseMeasure
{
    private readonly FakeMedia _media;
    private readonly Button _button;
    private readonly float[] _levels;
    private readonly UIElement _playIcon;
    private readonly UIElement _pauseIcon;
    private readonly List<(double Ms, bool Play)> _icons = [];
    private int _requests;
    private double _pauseAt;
    private double _confirmedAt;
    private double _resumeAt;
    private double _resumedAt;
    private double _nextAudio;

    public MusicPauseMeasure(HomePanel panel, FakeMedia media, MusicViewModel player)
    {
        _media = media;
        _button = (Button)panel.FindName("PlayPauseButton");
        // Eski sürümde iki Path isimsizdi. Grid sırası oynat, duraklat.
        var icons = ((Grid)_button.Content).Children;
        _playIcon = panel.FindName("PlayIcon") as UIElement ?? icons[0];
        _pauseIcon = panel.FindName("PauseIcon") as UIElement ?? icons[1];
        _levels = new float[player.Spectrum.Levels.Length];
        _media.PlayPauseRequested = () => _requests++;
    }

    private void Press(int expected)
    {
        if (_button.Command is not { } command || !command.CanExecute(_button.CommandParameter))
            throw new InvalidOperationException("Oynatma komutu hazır değil.");
        command.Execute(_button.CommandParameter);
        if (_requests != expected)
            throw new InvalidOperationException("Düğme komutu oynatıcıya ulaşmadı.");
    }

    public bool Step(double ms, AkintiWave wave, MusicViewModel player, List<MusicFlowSample> rows, ref Point[] previous)
    {
        // Komuttan önce örnekle. İlk değişim, komuttan sonraki ilk WPF karesinde görülebilir.
        if (ms > 550)
        {
            if (_playIcon.IsVisible == _pauseIcon.IsVisible)
                throw new InvalidOperationException("Oynat ve duraklat simgelerinden tam biri görünmeli.");
            _icons.Add((ms, _playIcon.IsVisible));
        }
        if (_pauseAt == 0 && ms >= 1100)
        {
            Press(1);
            _pauseAt = ms;
            return false; // Bu kare tıklamadan önce çizildi.
        }
        if (_pauseAt > 0 && _confirmedAt == 0 && ms >= _pauseAt + 1000)
        {
            _confirmedAt = ms;
            _media.Set(_media.Current! with { IsPlaying = false });
        }
        if (_confirmedAt > 0 && _resumeAt == 0 && ms >= _confirmedAt + 550)
        {
            Press(2);
            _resumeAt = ms;
        }
        if (_resumeAt > 0 && _resumedAt == 0 && ms >= _resumeAt + 1000)
        {
            _resumedAt = ms;
            _media.Set(_media.Current! with { IsPlaying = true });
        }

        // Onay gelene kadar akış sürer. Gerçek bir oynatıcı gibi devam onayından sonra tekrar veri verir.
        if ((_confirmedAt == 0 || _resumedAt > 0) && ms >= _nextAudio)
        {
            Array.Fill(_levels, 0.55f + 0.2f * (float)Math.Sin(ms / 300));
            player.Spectrum.Push(_levels);
            _nextAudio = ms + 60;
        }
        var stage = _pauseAt == 0 ? "play" : _confirmedAt == 0 ? "pending"
            : _resumeAt == 0 ? "paused" : _resumedAt == 0 ? "resumePending" : "resumed";
        if (ms > 550)
            rows.Add(MusicFlowSample.Read(wave, ms, stage, ref previous));
        return _resumedAt > 0 && ms >= _resumedAt + 700;
    }

    public void Report(string path, List<MusicFlowSample> rows, JsonSerializerOptions options)
    {
        var stages = rows.GroupBy(r => r.Stage).ToDictionary(g => g.Key, g =>
        {
            var samples = g.Where(s => s.Stage != "paused" || s.Ms >= _confirmedAt + 100).ToArray();
            return new
            {
                Frames = samples.Length,
                X = samples.Max(s => s.X) - samples.Min(s => s.X),
                Y = samples.Max(s => s.Y) - samples.Min(s => s.Y),
                WaveMoves = samples.Skip(1).Count(s => Math.Abs(s.Flow) > 0.001)
            };
        });
        var pending = stages["pending"];
        var paused = stages["paused"];
        var resumed = stages["resumed"];
        var pauseIcons = _icons.Where(i => i.Ms > _pauseAt && i.Ms <= _resumeAt).ToArray();
        var resumeIcons = _icons.Where(i => i.Ms > _resumeAt).ToArray();
        var pauseDelay = pauseIcons.First(i => i.Play).Ms - _pauseAt;
        var resumeDelay = resumeIcons.First(i => !i.Play).Ms - _resumeAt;
        var summary = new
        {
            Requests = _requests, ConfirmMs = _confirmedAt - _pauseAt, Stages = stages,
            PauseIconDelayMs = pauseDelay, ResumeIconDelayMs = resumeDelay,
            PauseIconFirstFrame = pauseIcons[0].Play, ResumeIconFirstFrame = !resumeIcons[0].Play,
            IconStable = _icons.Where(i => i.Ms <= _pauseAt).All(i => !i.Play)
                && pauseIcons.SkipWhile(i => !i.Play).All(i => i.Play)
                && resumeIcons.SkipWhile(i => i.Play).All(i => !i.Play),
            ImmediateStop = pending.X < 0.01 && pending.Y < 0.01 && pending.WaveMoves == 0,
            ConfirmedStop = paused.X < 0.01 && paused.Y < 0.01 && paused.WaveMoves == 0,
            StartedAgain = resumed.X > 0.1 && resumed.WaveMoves > 1
        };
        File.WriteAllText(path, JsonSerializer.Serialize(new { summary, rows }, options));
        Console.WriteLine(JsonSerializer.Serialize(summary, options));
        // Eski sürümün gecikmesini de raporlayabilmek için ImmediateStop karşılaştırma ölçütüdür.
        if (stages["play"].WaveMoves < 2 || pending.Frames < 3 || !summary.ConfirmedStop || !summary.StartedAgain || !summary.IconStable)
            throw new InvalidOperationException("Duraklatma ve devam kareleri doğrulanamadı.");
    }
}
