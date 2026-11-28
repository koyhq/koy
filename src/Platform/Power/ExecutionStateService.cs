using Koy.Core.Power;
using Windows.Win32;
using Windows.Win32.System.Power;

namespace Koy.Platform.Power;

/// <summary>
/// Uyku ve ekran kapanmasını SetThreadExecutionState ile engeller. Durum iş parçacığı başınadır, bu yüzden her etkinleştirme
/// kendi özel iş parçacığında kurulur, bırakılana kadar orada bekler (bekleyiş: CPU kullanmaz), bırakınca
/// ES_CONTINUOUS ile temizleyip biter. Etkin değilken hiçbir iş parçacığı yoktur.
/// </summary>
public sealed class ExecutionStateService : IExecutionStateSetter
{
    private sealed class Worker
    {
        public bool Released;
        public Thread? Thread;
    }

    private readonly object _gate = new();
    private Worker? _worker;
    private bool _disposed;

    public void Apply(bool required)
    {
        Worker? stopping;
        lock (_gate)
        {
            if (required)
            {
                if (_disposed || _worker is not null)
                    return;

                var worker = new Worker();
                worker.Thread = new Thread(() => Run(worker)) { IsBackground = true, Name = "Koy.KeepAwake" };
                _worker = worker;
                worker.Thread.Start();
                return;
            }

            stopping = _worker;
            _worker = null;
        }

        if (stopping is null)
            return;

        lock (stopping)
        {
            stopping.Released = true;
            Monitor.PulseAll(stopping);
        }

        // Temizleme kısa sürer; bekleme sınırlı (arayüz iş parçacığını kilitlemesin).
        stopping.Thread?.Join(TimeSpan.FromSeconds(2));
    }

    private static void Run(Worker worker)
    {
        PInvoke.SetThreadExecutionState(
            EXECUTION_STATE.ES_CONTINUOUS | EXECUTION_STATE.ES_SYSTEM_REQUIRED | EXECUTION_STATE.ES_DISPLAY_REQUIRED);
        // Olay bekleyişi (Monitor): bırakılana kadar CPU kullanmaz.
        lock (worker)
        {
            while (!worker.Released)
                Monitor.Wait(worker);
        }

        PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS);
    }

    public void Dispose()
    {
        lock (_gate)
            _disposed = true;

        Apply(false);
    }
}
