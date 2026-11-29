using Koy.Core.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Koy.Platform.Shell;

/// <summary>
/// Renk seçici açıkken kurulan kısa ömürlü fare + klavye kancası (WH_MOUSE_LL / WH_KEYBOARD_LL, kendi iş parçacığında).
/// Sol/sağ tuşu ve Esc'i yutar: altındaki pencere tıklamayı almaz, odak çalınmaz. Fare hareketi geçer ve
/// yalnız son konum bildirilir (bekleyen bildirim varken yenisi gönderilmez). Eylemler <c>post</c> ile arayüz iş
/// parçacığına taşınır. Seçici bitince <see cref="Dispose"/> iki kancayı ve iş parçacığını söker.
/// </summary>
public sealed unsafe class ColorPickerHook : IDisposable
{
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonDown = 0x0204;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WmSysKeyDown = 0x0104;
    private const uint WmSysKeyUp = 0x0105;
    private const uint WmQuit = 0x0012;
    private const uint VkEscape = 0x1B;

    private readonly Action<Action> _post;
    private readonly Action<int, int> _onMove;
    private readonly Action<int, int> _onAccept;
    private readonly Action _onCancel;
    private readonly HOOKPROC _mouseProc;
    private readonly HOOKPROC _keyProc;
    private readonly object _gate = new();

    private Thread? _thread;
    private uint _threadId;
    private bool _disposed;
    private long _latestMove;
    private int _movePending;

    public ColorPickerHook(Action<Action> post, Action<int, int> onMove, Action<int, int> onAccept, Action onCancel)
    {
        _post = post;
        _onMove = onMove;
        _onAccept = onAccept;
        _onCancel = onCancel;
        _mouseProc = MouseCallback;
        _keyProc = KeyCallback;
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _thread is not null)
                return;

            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Koy renk secici kancasi" };
            _thread.Start();
            ready.Wait(TimeSpan.FromSeconds(1));
        }
    }

    private void Run(ManualResetEventSlim ready)
    {
        try
        {
            _threadId = PInvoke.GetCurrentThreadId();
            using var module = PInvoke.GetModuleHandle((string?)null);
            using var mouse = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, _mouseProc, module, 0);
            using var keyboard = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _keyProc, module, 0);
            ready.Set();

            if (mouse.IsInvalid || keyboard.IsInvalid)
            {
                CrashLog.Write("ColorPickerHook", new System.ComponentModel.Win32Exception());
                _post(_onCancel);
                return;
            }

            while (PInvoke.GetMessage(out var msg, HWND.Null, 0, 0) > 0)
            {
                PInvoke.TranslateMessage(msg);
                PInvoke.DispatchMessage(msg);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("ColorPickerHook.Run", ex);
            ready.Set();
        }
    }

    private LRESULT MouseCallback(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code >= 0)
        {
            try
            {
                var msg = (uint)wParam.Value;
                var pt = ((MSLLHOOKSTRUCT*)lParam.Value)->pt;
                switch (msg)
                {
                    case WmMouseMove:
                        Interlocked.Exchange(ref _latestMove, ((long)pt.X << 32) | (uint)pt.Y);
                        if (Interlocked.Exchange(ref _movePending, 1) == 0)
                            _post(DeliverMove);
                        break;
                    case WmLButtonDown:
                    case WmRButtonDown:
                        return new LRESULT(1);
                    case WmLButtonUp:
                        _post(() => _onAccept(pt.X, pt.Y));
                        return new LRESULT(1);
                    case WmRButtonUp:
                        _post(_onCancel);
                        return new LRESULT(1);
                }
            }
            catch (Exception ex)
            {
                CrashLog.Write("ColorPickerHook.Mouse", ex);
            }
        }

        return PInvoke.CallNextHookEx(HHOOK.Null, code, wParam, lParam);
    }

    private LRESULT KeyCallback(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code >= 0)
        {
            try
            {
                var msg = (uint)wParam.Value;
                if (((KBDLLHOOKSTRUCT*)lParam.Value)->vkCode == VkEscape)
                {
                    if (msg is WmKeyDown or WmSysKeyDown)
                        _post(_onCancel);
                    if (msg is WmKeyDown or WmSysKeyDown or WmKeyUp or WmSysKeyUp)
                        return new LRESULT(1);
                }
            }
            catch (Exception ex)
            {
                CrashLog.Write("ColorPickerHook.Key", ex);
            }
        }

        return PInvoke.CallNextHookEx(HHOOK.Null, code, wParam, lParam);
    }

    private void DeliverMove()
    {
        var packed = Interlocked.Read(ref _latestMove);
        Interlocked.Exchange(ref _movePending, 0);
        _onMove((int)(packed >> 32), (int)(packed & 0xFFFFFFFF));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            if (_thread is null)
                return;

            if (_threadId != 0)
                PInvoke.PostThreadMessage(_threadId, WmQuit, default, default);

            _thread.Join(TimeSpan.FromSeconds(1));
            _thread = null;
            _threadId = 0;
        }
    }
}
