using System.Diagnostics;
using System.Runtime.InteropServices;
using Koy.Core.Diagnostics;
using Koy.Core.Shell;
using Koy.Core.SystemStats;
using Koy.Platform.Display;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;
using Windows.Win32.System.Diagnostics.ToolHelp;
using Windows.Win32.System.SystemInformation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Koy.Platform.SystemStats;

/// <summary>
/// "RAM temizle": seçilen süreçlere EmptyWorkingSet. Yükseltme istemez; erişilemeyen (yükseltilmiş, korumalı) süreç atlanır.
/// Bekleme listesi ve sistem önbelleği boşaltılmaz: Windows onları zaten kullanılabilir sayar ve yönetici yetkisi gerekir.
/// Tarama yalnız basınca, thread pool'da yapılır.
/// </summary>
public sealed class MemoryCleaner : IMemoryCleaner
{
    // Değişmiş sayfalar diske yazılana ya da sıkıştırılana kadar "kullanılabilir" sayılmaz; hemen ölçmek sonucu düşük gösterir (denemede 1 GB için 3. sn +149, 5. sn +348 MB).
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CpuSampleTime = TimeSpan.FromMilliseconds(500);
    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    // Süreç başına tek temizlik: ikinci ekrandaki çentik ya da ayar değişince yeniden kurulan çentik sürene katılır.
    private static readonly Lock Gate = new();
    private static Task<MemoryCleanResult?>? _current;

    public Task<MemoryCleanResult?> CleanAsync()
    {
        lock (Gate)
        {
            if (_current is null || _current.IsCompleted)
                _current = Task.Run(RunAsync);
            return _current;
        }
    }

    private static async Task<MemoryCleanResult?> RunAsync()
    {
        try
        {
            var before = Read();
            var trimmed = Trim();
            await Task.Delay(SettleTime).ConfigureAwait(false);
            var after = Read();
            return before is null || after is null ? null : new MemoryCleanResult(before.Value, after.Value, trimmed);
        }
        catch (Exception ex)
        {
            CrashLog.Write("MemoryCleaner.CleanAsync", ex);
            return null;
        }
    }

    /// <summary>Boşaltılan çalışma kümelerinin toplamını verir.</summary>
    private static long Trim()
    {
        var processes = ListProcesses();
        // En sona bırakılır: liste ile boşaltma arasında kullanıcı başka uygulamaya geçmiş olabilir.
        var busy = AudioProcessIds();
        busy.UnionWith(VisibleProcessIds());
        var targets = MemoryCleanPolicy.SelectTargets(processes, busy, Environment.ProcessId).ToHashSet();
        return processes.Where(p => targets.Contains(p.Pid) && TryEmpty(p.Pid)).Sum(p => p.WorkingSetBytes);
    }

    private static bool TryEmpty(int pid)
    {
        var handle = PInvoke.OpenProcess(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_SET_QUOTA, false, (uint)pid);
        if (handle.IsNull)
            return false;

        try
        {
            return PInvoke.K32EmptyWorkingSet(handle);
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }
    }

    private static List<MemoryCleanProcess> ListProcesses()
    {
        var parents = ParentProcessIds();
        var cpuBefore = CpuTimes();
        var start = Stopwatch.GetTimestamp();
        Thread.Sleep(CpuSampleTime);
        var cpuAfter = CpuTimes();
        var elapsed = Stopwatch.GetElapsedTime(start);
        var result = new List<MemoryCleanProcess>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    result.Add(new MemoryCleanProcess(p.Id, parents.GetValueOrDefault(p.Id), p.ProcessName, p.SessionId, p.WorkingSet64,
                        cpuBefore.TryGetValue(p.Id, out var a) && cpuAfter.TryGetValue(p.Id, out var b) && MemoryCleanPolicy.IsWorking(b - a, elapsed)));
                }
                catch (InvalidOperationException)
                {
                    // Süreç bu arada kapanmış.
                }
            }
        }

        return result;
    }

    private static Dictionary<int, TimeSpan> CpuTimes()
    {
        var times = new Dictionary<int, TimeSpan>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    times[p.Id] = p.TotalProcessorTime;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    // Kapanmış ya da erişilemeyen süreç; erişilemeyen zaten boşaltılamaz.
                }
            }
        }

        return times;
    }

    private static unsafe Dictionary<int, int> ParentProcessIds()
    {
        var parents = new Dictionary<int, int>();
        var snapshot = PInvoke.CreateToolhelp32Snapshot(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
        // Ebeveynler bilinmeden kullanılan uygulamanın alt süreçleri korunamaz: temizlik yapılmaz.
        if (snapshot == new HANDLE(-1)) // INVALID_HANDLE_VALUE
            throw new System.ComponentModel.Win32Exception();

        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
            for (var ok = PInvoke.Process32FirstW(snapshot, &entry); ok; ok = PInvoke.Process32NextW(snapshot, &entry))
                parents[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
        }
        finally
        {
            PInvoke.CloseHandle(snapshot);
        }

        return parents;
    }

    /// <summary>
    /// Kullanıcının baktığı uygulamalar: ön plandaki ve ekranda bir parçası görünen her pencere (karar: MemoryCleanVisibility).
    /// Yalnız ön plana bakmak yetmez: çentik açılınca odak Koy'da olabilir.
    /// </summary>
    private static unsafe HashSet<int> VisibleProcessIds()
    {
        var windows = new List<MemoryCleanWindow>();
        var ownPid = Environment.ProcessId;
        // EnumWindows üstten alta sıralar.
        PInvoke.EnumWindows((HWND hwnd, LPARAM _) =>
        {
            if (!PInvoke.IsWindowVisible(hwnd) || IsCloaked(hwnd))
                return true;

            var pid = ProcessIdOf(hwnd);
            if (pid == 0 || pid == ownPid || !HasTitle(hwnd) || hwnd == PInvoke.GetShellWindow())
                return true;

            const WINDOW_EX_STYLE floating = WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
            var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
            windows.Add(new MemoryCleanWindow(pid, BoundsOf(hwnd), (style & floating) != 0 || IsTranslucent(hwnd, style), PInvoke.IsIconic(hwnd)));
            return true;
        }, 0);

        using var monitors = new MonitorService();
        var screens = monitors.GetMonitors().Select(m => m.WorkArea).ToList();
        return [ProcessIdOf(PInvoke.GetForegroundWindow()), .. MemoryCleanVisibility.VisiblePids(windows, screens)];
    }

    // Katmanlı pencere saydam olabilir; tam opaksa (Electron uygulamaları) sıradan pencere gibi arkasını örter. Okunamıyorsa saydam sayılır.
    private static unsafe bool IsTranslucent(HWND hwnd, WINDOW_EX_STYLE style)
    {
        if ((style & WINDOW_EX_STYLE.WS_EX_LAYERED) == 0)
            return false;

        byte alpha;
        LAYERED_WINDOW_ATTRIBUTES_FLAGS flags;
        return !PInvoke.GetLayeredWindowAttributes(hwnd, null, &alpha, &flags)
            || flags != LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA || alpha != byte.MaxValue;
    }

    // GetWindowRect görünmez boyutlandırma kenarını da sayar; yan yana pencerelerin arasından görünen uygulama örtülü sanılırdı.
    private static unsafe WindowRect BoundsOf(HWND hwnd)
    {
        RECT r;
        if (PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)).Failed
            && !PInvoke.GetWindowRect(hwnd, out r))
            return WindowRect.Empty;
        return new WindowRect(r.left, r.top, r.right, r.bottom);
    }

    // Mağaza uygulamasının çerçevesi ortak ApplicationFrameHost'undur; asıl süreç alt pencerededir; bulunamazsa 0.
    private static unsafe int ProcessIdOf(HWND hwnd)
    {
        if (hwnd.IsNull)
            return 0;

        var pid = OwnerOf(hwnd);
        Span<char> buffer = stackalloc char[64];
        int length;
        fixed (char* ptr = buffer)
            length = PInvoke.GetClassName(hwnd, ptr, buffer.Length);
        if (!buffer[..length].SequenceEqual("ApplicationFrameWindow"))
            return pid;

        var inner = 0;
        PInvoke.EnumChildWindows(hwnd, (HWND child, LPARAM _) =>
        {
            var childPid = OwnerOf(child);
            if (childPid == 0 || childPid == pid)
                return true;
            inner = childPid;
            return false;
        }, 0);
        return inner;
    }

    private static unsafe int OwnerOf(HWND hwnd)
    {
        uint pid = 0;
        return PInvoke.GetWindowThreadProcessId(hwnd, &pid) == 0 ? 0 : (int)pid;
    }

    private static unsafe bool HasTitle(HWND hwnd)
    {
        Span<char> buffer = stackalloc char[2];
        fixed (char* ptr = buffer)
            return PInvoke.GetWindowText(hwnd, ptr, buffer.Length) > 0;
    }

    private static unsafe bool IsCloaked(HWND hwnd)
    {
        var cloaked = 0;
        return PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(int)).Succeeded && cloaked != 0;
    }

    /// <summary>Şu an ses çalan ya da mikrofon kullanan süreçler (müzik, görüşme, kayıt): boşaltılırsa ses takılabilir.</summary>
    private static HashSet<int> AudioProcessIds()
    {
        var result = new HashSet<int>();
        object? enumeratorObj = null;
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator);
            enumeratorObj = type is null ? null : Activator.CreateInstance(type);
            if (enumeratorObj is not IMMDeviceEnumerator enumerator)
                return result;

            enumerator.EnumAudioEndpoints(EDataFlow.eAll, DEVICE_STATE.DEVICE_STATE_ACTIVE, out var devices);
            try
            {
                devices.GetCount(out var count);
                for (uint i = 0; i < count; i++)
                {
                    devices.Item(i, out var device);
                    try
                    {
                        AddActiveSessions(device, result);
                    }
                    catch (Exception ex)
                    {
                        // Tek aygıtın hatası (o an çıkarılan kulaklık) öbür aygıtlardaki uygulamaları korumasız bırakmasın.
                        CrashLog.Write("MemoryCleaner.AddActiveSessions", ex);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(devices);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("MemoryCleaner.AudioProcessIds", ex);
        }
        finally
        {
            if (enumeratorObj is not null)
                Marshal.ReleaseComObject(enumeratorObj);
        }

        return result;
    }

    private static unsafe void AddActiveSessions(IMMDevice device, HashSet<int> result)
    {
        var iid = typeof(IAudioSessionManager2).GUID;
        device.Activate(&iid, CLSCTX.CLSCTX_ALL, null, out var managerObj);
        IAudioSessionEnumerator? sessions = null;
        try
        {
            sessions = ((IAudioSessionManager2)managerObj).GetSessionEnumerator();
            sessions.GetCount(out var count);
            for (var i = 0; i < count; i++)
            {
                sessions.GetSession(i, out var session);
                try
                {
                    session.GetState(out var state);
                    if (state != AudioSessionState.AudioSessionStateActive || session is not IAudioSessionControl2 control)
                        continue;
                    control.GetProcessId(out var pid);
                    result.Add((int)pid);
                }
                finally
                {
                    Marshal.ReleaseComObject(session);
                }
            }
        }
        finally
        {
            if (sessions is not null)
                Marshal.ReleaseComObject(sessions);
            Marshal.ReleaseComObject(managerObj);
        }
    }

    private static MemoryReading? Read()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return PInvoke.GlobalMemoryStatusEx(ref mem) ? new MemoryReading((long)mem.ullAvailPhys, (long)(mem.ullTotalPageFile - mem.ullAvailPageFile)) : null;
    }
}
