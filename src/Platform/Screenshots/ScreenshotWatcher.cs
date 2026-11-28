using System.IO;
using Koy.Core.Screenshots;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace Koy.Platform.Screenshots;

/// <summary>
/// Windows'un ekran görüntüsü klasörünü (Win+PrtScn, Ekran Alıntısı Aracı otomatik kaydı) izler. Olay tabanlı
/// FileSystemWatcher: yoklama zamanlayıcısı yok. Olay gelince dosya yazımı bitene kadar kısa aralıklarla açılmayı dener
/// (<see cref="ScreenshotReadyPolicy"/>), sonra <see cref="ScreenshotSaved"/> yükseltir. Yalnız ayar açıkken kurulur (AGENTS #5).
/// </summary>
public sealed class ScreenshotWatcher : IScreenshotWatcher
{
    private readonly ScreenshotEventGate _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private FileSystemWatcher? _watcher;
    private volatile bool _disposed;

    public event Action<string>? ScreenshotSaved;

    /// <summary>İzlenen klasör; izleme kurulamadıysa null.</summary>
    public string? Folder { get; private set; }

    public ScreenshotWatcher()
    {
        Start();
    }

    /// <summary>Windows'un Screenshots klasörü; çözülemezse Resimler\Screenshots.</summary>
    public static string? ResolveFolder()
    {
        string? known = null;
        try
        {
            known = GetKnownFolder();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            // Bilinen klasör sorulamadı: Resimler\Screenshots'a düşülür.
        }

        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        return ScreenshotFolderResolver.Resolve(known, pictures, Directory.Exists);
    }

    private static unsafe string? GetKnownFolder()
    {
        var id = PInvoke.FOLDERID_Screenshots;
        // Çıkış bir SafeHandle: bırakılınca CoTaskMemFree kendiliğinden çağrılır.
        var hr = PInvoke.SHGetKnownFolderPath(id, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, null, out var path);
        using (path)
        {
            return hr.Succeeded ? path.ToString() : null;
        }
    }

    private void Start()
    {
        try
        {
            var folder = ResolveFolder();
            if (folder is null)
                return;

            // Klasör henüz yoksa (hiç ekran görüntüsü alınmamış) oluşturulur; Windows da aynı yolu kullanır.
            Directory.CreateDirectory(folder);

            var watcher = new FileSystemWatcher(folder)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                IncludeSubdirectories = false,
                InternalBufferSize = 8192
            };
            watcher.Created += OnFileEvent;
            watcher.Renamed += OnFileEvent;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
            Folder = folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            // İzleme kurulamazsa kart çıkmaz; uygulama etkilenmez.
            _watcher?.Dispose();
            _watcher = null;
        }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        if (_disposed || !_gate.TryBegin(e.FullPath, DateTimeOffset.UtcNow))
            return;

        _ = ProcessAsync(e.FullPath, _cts.Token);
    }

    private async Task ProcessAsync(string path, CancellationToken token)
    {
        var ready = false;
        try
        {
            await Task.Delay(ScreenshotReadyPolicy.SettleDelay, token).ConfigureAwait(false);

            for (var attempt = 1; ; attempt++)
            {
                if (TryOpenForRead(path))
                {
                    ready = true;
                    break;
                }

                if (!ScreenshotReadyPolicy.ShouldRetry(attempt))
                    break;

                await Task.Delay(ScreenshotReadyPolicy.BackoffAfter(attempt), token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            _gate.Complete(path, DateTimeOffset.UtcNow);
        }

        if (!ready || _disposed)
            return;

        // Görev arka planda, gözlenmeden çalışır: abone hatası sessizce kaybolmasın.
        try
        {
            ScreenshotSaved?.Invoke(path);
        }
        catch (Exception ex)
        {
            Koy.Core.Diagnostics.CrashLog.Write("ScreenshotWatcher.ScreenshotSaved abonesi", ex);
        }
    }

    // Yazan uygulama dosyayı tutarken paylaşımsız açma başarısız olur; boş dosya da henüz yazılmamış sayılır.
    private static bool TryOpenForRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return stream.Length > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _cts.Cancel();

        if (_watcher is { } w)
        {
            w.EnableRaisingEvents = false;
            w.Dispose();
            _watcher = null;
        }

        _cts.Dispose();
    }
}
