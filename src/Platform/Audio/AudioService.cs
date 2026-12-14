using System.Runtime.InteropServices;
using Koy.Core.Audio;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;
using Windows.Win32.Media.Audio.Endpoints;
using Windows.Win32.System.Com;

namespace Koy.Platform.Audio;

/// <summary>
/// Varsayılan çıkış aygıtının ses düzeyi ve sessizi. Varsayılan aygıt değişince (kulaklık takıldı, HDMI, uykudan dönüşte
/// sürücü aygıtı yeniden kurdu) yeni aygıta yeniden bağlanır; yoksa dock, çentik ve OSD'nin ayrı örnekleri
/// farklı aygıtların durumunu gösterip birbirinin tersi olur.
/// </summary>
public sealed class AudioService : IAudioService
{
    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIAudioEndpointVolume = typeof(IAudioEndpointVolume).GUID;

    private readonly Lock _gate = new();
    private IMMDeviceEnumerator? _enumerator;
    private DeviceClient? _deviceClient;
    private IAudioEndpointVolume? _endpointVolume;
    private VolumeCallback? _callback;
    private int _rebindQueued;
    private bool _disposed;

    public float Volume { get; private set; }
    public bool IsMuted { get; private set; }

    public event EventHandler<AudioStateChangedEventArgs>? StateChanged;

    public AudioService()
    {
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator);
            if (enumeratorType is null || Activator.CreateInstance(enumeratorType) is not IMMDeviceEnumerator enumerator)
                return;

            _enumerator = enumerator;
            _deviceClient = new DeviceClient(this);
            _enumerator.RegisterEndpointNotificationCallback(_deviceClient);
        }
        catch
        {
            // Ses aygıtı yöneticisi yoksa ya da COM hatası: servis sessizce boş kalır.
        }

        Bind();
        RefreshState();
    }

    /// <summary>O anki varsayılan çıkış aygıtına bağlanır; eskisinin bildirimi bırakılır.</summary>
    private void Bind()
    {
        lock (_gate)
        {
            if (_disposed || _enumerator is null)
                return;

            ReleaseEndpoint();
            try
            {
                _enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var device);
                if (device is null)
                    return;

                try
                {
                    var iid = IidIAudioEndpointVolume;
                    unsafe
                    {
                        device.Activate(&iid, CLSCTX.CLSCTX_ALL, null, out var obj);
                        _endpointVolume = obj as IAudioEndpointVolume;
                    }

                    if (_endpointVolume is not null)
                    {
                        _callback = new VolumeCallback(this);
                        _endpointVolume.RegisterControlChangeNotify(_callback);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
            catch
            {
                // Çıkış aygıtı yok (hepsi çıkarıldı): sonraki aygıt bildirimi yeniden dener.
                ReleaseEndpoint();
            }
        }
    }

    private void ReleaseEndpoint()
    {
        if (_endpointVolume is not null && _callback is not null)
        {
            try
            {
                _endpointVolume.UnregisterControlChangeNotify(_callback);
            }
            catch
            {
            }
        }

        if (_endpointVolume is not null)
            Marshal.ReleaseComObject(_endpointVolume);

        _endpointVolume = null;
        _callback = null;
    }

    // Aygıt bildirimi içinde aygıt yöneticisine geri çağrı yapılmaz (Windows belgesi); iş havuzunda, birleştirilerek yapılır.
    private void QueueRebind()
    {
        if (_disposed || Interlocked.Exchange(ref _rebindQueued, 1) == 1)
            return;

        ThreadPool.QueueUserWorkItem(_ =>
        {
            Interlocked.Exchange(ref _rebindQueued, 0);
            Bind();
            RefreshState();
        });
    }

    public void RefreshState()
    {
        float level;
        bool muted;
        lock (_gate)
        {
            if (_endpointVolume is null)
                return;

            try
            {
                _endpointVolume.GetMasterVolumeLevelScalar(out level);
                _endpointVolume.GetMute(out var m);
                muted = m;
            }
            catch
            {
                return;
            }

            Volume = level;
            IsMuted = muted;
        }

        StateChanged?.Invoke(this, new AudioStateChangedEventArgs(level, muted));
    }

    public void SetVolume(float volume)
    {
        var clamped = Math.Clamp(volume, 0f, 1f);
        lock (_gate)
        {
            if (_endpointVolume is null)
                return;

            try
            {
                _endpointVolume.SetMasterVolumeLevelScalar(clamped, Guid.Empty);
            }
            catch
            {
                return;
            }

            Volume = clamped;
        }

        StateChanged?.Invoke(this, new AudioStateChangedEventArgs(clamped, IsMuted));
    }

    public void SetMute(bool isMuted)
    {
        lock (_gate)
        {
            if (_endpointVolume is null)
                return;

            try
            {
                _endpointVolume.SetMute(isMuted, Guid.Empty);
            }
            catch
            {
                return;
            }

            IsMuted = isMuted;
        }

        StateChanged?.Invoke(this, new AudioStateChangedEventArgs(Volume, isMuted));
    }

    public void ToggleMute()
    {
        // Önbellek yerine aygıtın kendisine bakılır: tersine çevirme hiçbir zaman eski bir değere göre yapılmaz.
        bool current;
        lock (_gate)
        {
            if (_endpointVolume is null)
                return;

            try
            {
                _endpointVolume.GetMute(out var m);
                current = m;
            }
            catch
            {
                current = IsMuted;
            }
        }

        SetMute(!current);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            ReleaseEndpoint();

            if (_enumerator is not null)
            {
                if (_deviceClient is not null)
                {
                    try
                    {
                        _enumerator.UnregisterEndpointNotificationCallback(_deviceClient);
                    }
                    catch
                    {
                    }
                }

                Marshal.ReleaseComObject(_enumerator);
                _enumerator = null;
            }

            _deviceClient = null;
        }
    }

    private sealed class VolumeCallback(AudioService service) : IAudioEndpointVolumeCallback
    {
        public unsafe void OnNotify(AUDIO_VOLUME_NOTIFICATION_DATA* pNotify)
        {
            if (pNotify != null)
                service.RefreshState();
        }
    }

    private sealed class DeviceClient(AudioService service) : IMMNotificationClient
    {
        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, PCWSTR pwstrDefaultDeviceId)
        {
            if (flow == EDataFlow.eRender && role == ERole.eMultimedia)
                service.QueueRebind();
        }

        // Aygıt kaybolup geri gelince (sürücü sıfırlandı, uykudan dönüş) varsayılan kimlik aynı kalsa da eski bağlantı ölür.
        public void OnDeviceStateChanged(PCWSTR pwstrDeviceId, DEVICE_STATE dwNewState) => service.QueueRebind();

        public void OnDeviceAdded(PCWSTR pwstrDeviceId) => service.QueueRebind();

        public void OnDeviceRemoved(PCWSTR pwstrDeviceId) => service.QueueRebind();

        public void OnPropertyValueChanged(PCWSTR pwstrDeviceId, PROPERTYKEY key)
        {
        }
    }
}
