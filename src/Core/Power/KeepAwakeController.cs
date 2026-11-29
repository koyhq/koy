namespace Koy.Core.Power;

/// <summary>
/// "Uyanık tut" durumunun tek sahibi: elle açma, Odak oturumu ve ayar birleşir (<see cref="KeepAwakePolicy"/>),
/// sonuç yalnız değişince <see cref="IExecutionStateSetter"/>'a iletilir. Zamanlayıcı ya da yoklama yoktur;
/// girdiler olaydan gelir. İş parçacığı güvenlidir; <see cref="Changed"/> çağıranın iş parçacığında tetiklenir.
/// </summary>
public sealed class KeepAwakeController(IExecutionStateSetter setter, bool autoDuringFocus = false) : IDisposable
{
    private readonly object _gate = new();
    private bool _manual;
    private bool _focusRunning;
    private bool _auto = autoDuringFocus;
    private bool _applied;
    private bool _disposed;

    /// <summary>Girdilerden biri değişti (neden de değişmiş olabilir: Odak → Elle).</summary>
    public event EventHandler? Changed;

    public bool ManualOn
    {
        get { lock (_gate) return _manual; }
    }

    public KeepAwakeReason Reason
    {
        get { lock (_gate) return KeepAwakePolicy.Decide(_manual, _auto, _focusRunning); }
    }

    /// <summary>Şu an uyku ve ekran kapanması engelleniyor mu.</summary>
    public bool IsActive => Reason != KeepAwakeReason.None;

    public void SetManual(bool on) => Update(() => _manual = on);

    public void ToggleManual() => Update(() => _manual = !_manual);

    public void SetFocusRunning(bool running) => Update(() => _focusRunning = running);

    public void SetAutoDuringFocus(bool enabled) => Update(() => _auto = enabled);

    private void Update(Action change)
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            change();
            var required = KeepAwakePolicy.Decide(_manual, _auto, _focusRunning) != KeepAwakeReason.None;
            if (required != _applied)
            {
                _applied = required;
                setter.Apply(required);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>İsteği bırakır ve kapanır (özellik durunca, uygulama çıkarken).</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _manual = false;
            _applied = false;
        }

        setter.Apply(false);
        setter.Dispose();
    }
}
