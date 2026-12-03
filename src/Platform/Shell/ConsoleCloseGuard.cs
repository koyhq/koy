using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Console;

namespace Koy.Platform.Shell;

/// <summary>
/// Konsoldan başlatıldığında (örn. <c>dotnet run</c>) Ctrl+C, Ctrl+Break veya terminal penceresini kapatma
/// (<c>CTRL_CLOSE_EVENT</c>) anında görev çubuğunu geri getirme kancası. WPF <c>OnExit</c> bu yollarda çalışmaz;
/// Windows kapatmadan önce bu geri çağrıya birkaç saniye temizlik süresi verir.
/// </summary>
public sealed class ConsoleCloseGuard : IDisposable
{
    private const uint CtrlCEvent = 0;
    private const uint CtrlBreakEvent = 1;
    private const uint CtrlCloseEvent = 2;
    private const uint CtrlLogoffEvent = 5;
    private const uint CtrlShutdownEvent = 6;

    private readonly PHANDLER_ROUTINE _handler;
    private readonly Action<bool> _onClosing;
    private int _triggered;
    private bool _registered;

    /// <param name="onClosing">Parametre <c>true</c> ise oturum kapanıyor (LOGOFF/SHUTDOWN); <c>false</c> ise konsol/süreç kapanıyor.</param>
    public ConsoleCloseGuard(Action<bool> onClosing)
    {
        _onClosing = onClosing;
        // Delegate alanda tutulur: GC toplarsa Win32 çağrısı çöker.
        _handler = OnCtrlEvent;
        try
        {
            _registered = PInvoke.SetConsoleCtrlHandler(_handler, true);
        }
        catch
        {
            _registered = false;
        }
    }

    private BOOL OnCtrlEvent(uint ctrlType)
    {
        if (ctrlType is CtrlCEvent or CtrlBreakEvent or CtrlCloseEvent or CtrlLogoffEvent or CtrlShutdownEvent
            && Interlocked.Exchange(ref _triggered, 1) == 0)
        {
            var isSessionEnding = ctrlType is CtrlLogoffEvent or CtrlShutdownEvent;
            try
            {
                _onClosing(isSessionEnding);
            }
            catch
            {
                // Kapatma sinyali işleyicisinden istisna çıkmamalı.
            }
        }

        // false: Windows'un varsayılan kapatma akışı sürsün.
        return false;
    }

    public void Dispose()
    {
        if (!_registered)
            return;

        _registered = false;
        try
        {
            PInvoke.SetConsoleCtrlHandler(_handler, false);
        }
        catch
        {
        }
    }
}
