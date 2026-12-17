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
    // Yalnız UiSnapshots süreci. Isınma ve ölçümde aynı kart, aynı kapak ve aynı sahte oynatıcı kullanılır.
    private static void MeasureMusicResources(string path)
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var track = new MediaInfo("Akıntı", "Ufuk", "Spotify.exe", true, FakeCover(300, 300));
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
            WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false,
            Left = SystemParameters.VirtualScreenLeft - 1600, Top = SystemParameters.VirtualScreenTop - 900
        };

        using var process = Process.GetCurrentProcess();
        var rows = new List<object>();
        const double mib = 1024.0 * 1024;
        var clock = Stopwatch.StartNew();
        var levels = new float[vm.Music.Spectrum.Levels.Length];
        var audio = new DispatcherTimer(DispatcherPriority.Normal);
        var packets = 0;
        double next = 0;

        // Rendering aboneliği boş kartı da sürekli uyandırır. Bu nedenle yalnız çalarken paket zamanlayıcısı var.
        audio.Tick += (_, _) =>
        {
            var now = clock.Elapsed.TotalSeconds;
            Array.Fill(levels, 0.5f + 0.25f * (float)Math.Sin(now / 0.3));
            vm.Music.Spectrum.Push(levels);
            packets++;
            next += 1.0 / 30;
            if (next <= now)
                next = now + 1.0 / 30;
            audio.Interval = TimeSpan.FromSeconds(Math.Max(0.001, next - now));
        };

        void Measure(string stage, bool visible, bool playing)
        {
            var warmStart = clock.Elapsed;
            PumpResourceWindow(2);
            var warmSeconds = (clock.Elapsed - warmStart).TotalSeconds;
            if (wave.IsVisible != visible || (visible && (wave.IsPlaying != playing || !wave.ShowSpectrum || wave.ActualWidth <= 0)))
                throw new InvalidOperationException($"Müzik kartı beklenen durumda değil ({stage}).");

            process.Refresh();
            var privateStart = process.PrivateMemorySize64;
            var workingStart = process.WorkingSet64;
            var initialPackets = packets;
            var cpuStart = process.TotalProcessorTime;
            var allocated = GC.GetTotalAllocatedBytes(precise: true);
            var start = clock.Elapsed;
            PumpResourceWindow(5);
            var elapsed = (clock.Elapsed - start).TotalSeconds;
            var bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
            process.Refresh();
            var cpu = (process.TotalProcessorTime - cpuStart).TotalSeconds;
            rows.Add(new
            {
                stage, warmSeconds, seconds = elapsed, audioPackets = packets - initialPackets,
                audioHz = (packets - initialPackets) / elapsed,
                cpuSeconds = cpu, cpuPercent = 100 * cpu / elapsed / Environment.ProcessorCount,
                privateStartMiB = privateStart / mib, privateMiB = process.PrivateMemorySize64 / mib,
                workingSetStartMiB = workingStart / mib, workingSetMiB = process.WorkingSet64 / mib,
                allocatedBytesPerSecond = bytes / elapsed, allocatedMiBPerSecond = bytes / elapsed / mib
            });
        }

        void StartAudio()
        {
            next = clock.Elapsed.TotalSeconds + 1.0 / 30;
            audio.Interval = TimeSpan.FromSeconds(1.0 / 30);
            audio.Start();
        }

        try
        {
            window.Show();
            StartAudio();
            PumpResourceWindow(2); // İlk WPF çizimi, kapak çözme ve sıcak kod yolları.
            audio.Stop();
            media.Set(track with { IsPlaying = false }, TimeSpan.FromSeconds(86));
            Measure("paused", visible: true, playing: false);
            media.Set(track, TimeSpan.FromSeconds(86));
            StartAudio();
            Measure("playing", visible: true, playing: true);
            audio.Stop();
            vm.Music.SetActive(false);
            window.Close();
            Measure("closed", visible: false, playing: true);
        }
        finally
        {
            audio.Stop();
            if (window.IsVisible)
                window.Close();
        }

        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            scope = "Koy.UiSnapshots process, offscreen 572x292 WPF HomePanel, software rendering, synthetic spectrum",
            logicalProcessors = Environment.ProcessorCount, initialWarmupSeconds = 2, rows
        }, IndentedJson));
    }

    private static void PumpResourceWindow(int seconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
    }
}
