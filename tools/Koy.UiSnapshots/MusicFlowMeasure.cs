using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Koy.App.Features.Home;
using Koy.App.Features.Music;
using Koy.Core.Media;
using Koy.Core.Notch;

namespace Koy.UiSnapshots;

public static partial class Program
{
    private static readonly JsonSerializerOptions FlowJson = new() { WriteIndented = true };

    // Ekran dışında yalnız HomePanel. AppBar, gerçek oynatıcı, mikrofon veya sistem sesi başlatılmaz.
    private static void MeasureMusicFlow(string path, bool checkPause = false)
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var track = new MediaInfo("Akıntı", "Ufuk", "Spotify.exe", true, null);
        using var media = new FakeMedia(track, liveClock: true);
        var set = MakeNotch(music: true, media: media);
        using var vm = set.Vm;
        vm.Controller.Expand(NotchPanel.Home);
        vm.ShowHomePageCommand.Execute(NotchHomePage.Music);
        vm.Music.SetActive(true);
        vm.Music.SetSpectrumAllowed(true);
        var panel = new HomePanel { Width = 572, Height = 292, DataContext = vm.Home };
        var wave = (AkintiWave)panel.FindName("MusicWave");
        var window = new Window
        {
            Content = panel, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false,
            Left = SystemParameters.VirtualScreenLeft - 1600, Top = SystemParameters.VirtualScreenTop - 900
        };

        var pauseCheck = checkPause ? new MusicPauseMeasure(panel, media, vm.Music) : null;
        var rows = new List<MusicFlowSample>();
        var frame = new DispatcherFrame();
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        timeout.Tick += (_, _) => frame.Continue = false;
        var previous = Array.Empty<Point>();
        var levels = new float[vm.Music.Spectrum.Levels.Length];
        var clock = new Stopwatch();
        var lastTime = TimeSpan.MinValue;
        double nextAudio = 0;
        var packets = 0;
        var paused = false;
        var seeking = false;
        var released = false;
        Exception? failure = null;

        void SampleFrame(object? sender, EventArgs args)
        {
            if (args is not RenderingEventArgs render || render.RenderingTime == lastTime)
                return;
            lastTime = render.RenderingTime;
            try
            {
                var ms = clock.Elapsed.TotalMilliseconds;
                if (pauseCheck is not null)
                {
                    if (pauseCheck.Step(ms, wave, vm.Music, rows, ref previous))
                        frame.Continue = false;
                    return;
                }
                if (ms >= 3600 && !paused)
                {
                    paused = true;
                    media.Set(track with { IsPlaying = false });
                }
                if (!paused && ms >= nextAudio)
                {
                    Array.Fill(levels, 0.5f + 0.25f * (float)Math.Sin(ms / 300));
                    vm.Music.Spectrum.Push(levels);
                    packets++;
                    nextAudio += 100;
                }
                if (ms >= 4200 && !seeking)
                {
                    seeking = vm.Music.BeginScrub(0.72);
                    if (!seeking)
                        throw new InvalidOperationException("Sarma başlayamadı.");
                }
                if (ms >= 4500 && !released)
                {
                    released = true;
                    // FakeMedia.SeekAsync eşzamanlı tamamlanır.
                    if (!vm.Music.EndScrub().IsCompletedSuccessfully)
                        throw new InvalidOperationException("Sahte oynatıcı sarmayı tamamlamadı.");
                }

                var stage = ms switch
                {
                    >= 600 and < 3600 => "play",
                    >= 3750 and < 4200 => "pause",
                    >= 4300 and < 4500 => "scrub",
                    >= 4600 => "seek",
                    _ => null
                };
                if (stage is not null)
                    rows.Add(MusicFlowSample.Read(wave, ms, stage, ref previous));
                if (ms >= 4900)
                    frame.Continue = false;
            }
            catch (Exception ex)
            {
                failure = ex;
                frame.Continue = false;
            }
        }

        try
        {
            window.Show();
            clock.Start();
            timeout.Start();
            CompositionTarget.Rendering += SampleFrame;
            Dispatcher.PushFrame(frame);
            if (failure is not null)
                throw new InvalidOperationException("Akıntı ölçümü başarısız.", failure);
            if (pauseCheck is not null)
                pauseCheck.Report(path, rows, FlowJson);
            else
                WriteFlowReport(path, rows, wave.ActualWidth, packets);
        }
        finally
        {
            CompositionTarget.Rendering -= SampleFrame;
            timeout.Stop();
            window.Close();
        }
    }

    private static void WriteFlowReport(string path, List<MusicFlowSample> rows, double width, int packets)
    {
        var play = rows.Where(r => r.Stage == "play").ToArray();
        var pause = rows.Where(r => r.Stage == "pause").ToArray();
        if (play.Length < 3 || pause.Length < 2 || !rows.Any(r => r.Stage == "scrub") || !rows.Any(r => r.Stage == "seek"))
            throw new InvalidOperationException("Yeterli WPF karesi alınamadı.");

        var steps = play.Zip(play.Skip(1), (a, b) => (X: b.X - a.X, Y: b.Y - a.Y, Ms: b.Ms - a.Ms, b.Flow)).ToArray();
        var summary = new
        {
            Width = width, AudioPackets = packets, Frames = play.Length,
            SampleHz = 1000 / steps.Average(s => s.Ms), MaxFrameMs = steps.Max(s => s.Ms),
            MovesX = steps.Count(s => Math.Abs(s.X) > 0.0001), MovesY = steps.Count(s => Math.Abs(s.Y) > 0.0001),
            MaxStepX = steps.Max(s => Math.Abs(s.X)), MaxStepY = steps.Max(s => Math.Abs(s.Y)),
            Backwards = steps.Count(s => s.X < -0.0001), TravelX = play[^1].X - play[0].X,
            WaveRight = steps.Count(s => s.Flow > 0.001), WaveLeft = steps.Count(s => s.Flow < -0.001),
            MaxTraceError = rows.Max(r => r.Offset),
            PauseX = pause.Max(r => r.X) - pause.Min(r => r.X), PauseY = pause.Max(r => r.Y) - pause.Min(r => r.Y),
            SeekError = rows.Where(r => r.Stage is "scrub" or "seek").Max(r => Math.Abs(r.X - 0.72 * width))
        };
        File.WriteAllText(path, JsonSerializer.Serialize(new { summary, rows }, FlowJson));
        Console.WriteLine(JsonSerializer.Serialize(summary, FlowJson));
        if (summary.MaxTraceError > 0.1 || summary.PauseX > 0.1 || summary.PauseY > 0.1 || summary.SeekError > 0.1)
            throw new InvalidOperationException("Nokta, duraklatma veya sarma beklenen konumdan saptı.");
    }
}
