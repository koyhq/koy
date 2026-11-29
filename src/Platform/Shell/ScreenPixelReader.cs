using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Koy.Platform.Shell;

/// <summary>
/// Ekrandan küçük bir kareyi (renk seçici büyüteci) GDI BitBlt ile okur. Bellek DC'si ve DIB bölümü bir kez kurulur,
/// her okumada yeniden kullanılır; yalnız renk seçici açıkken yaşar. Koordinatlar sanal masaüstü fiziksel pikselidir
/// (süreç PerMonitorV2 olduğundan ekran DC'si de fiziksel pikselde çalışır). Ekran dışı pikseller siyah gelir.
/// </summary>
public sealed unsafe class ScreenPixelReader : IDisposable
{
    private readonly int _size;
    private HDC _memDc;
    private HBITMAP _bitmap;
    private HGDIOBJ _previous;
    private uint* _bits;

    public ScreenPixelReader(int size)
    {
        _size = size;
        _memDc = PInvoke.CreateCompatibleDC(HDC.Null);

        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = size;
        info.bmiHeader.biHeight = -size; // yukarıdan aşağıya satırlar
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;

        void* bits;
        _bitmap = PInvoke.CreateDIBSection(_memDc, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        _bits = (uint*)bits;
        if (!_bitmap.IsNull)
            _previous = PInvoke.SelectObject(_memDc, _bitmap);
    }

    /// <summary>(left, top) köşeli kareyi okur; <paramref name="argb"/> en az size*size uzunlukta olmalı. Başarısızsa false.</summary>
    public bool Read(int left, int top, Span<uint> argb)
    {
        if (_bits is null || _bitmap.IsNull || argb.Length < _size * _size)
            return false;

        var screen = PInvoke.GetDC(HWND.Null);
        if (screen.IsNull)
            return false;

        try
        {
            if (!PInvoke.BitBlt(_memDc, 0, 0, _size, _size, screen, left, top, ROP_CODE.SRCCOPY))
                return false;
        }
        finally
        {
            _ = PInvoke.ReleaseDC(HWND.Null, screen);
        }

        new ReadOnlySpan<uint>(_bits, _size * _size).CopyTo(argb);
        return true;
    }

    public void Dispose()
    {
        if (!_memDc.IsNull)
        {
            if (!_previous.IsNull)
                PInvoke.SelectObject(_memDc, _previous);
            if (!_bitmap.IsNull)
                PInvoke.DeleteObject(_bitmap);
            PInvoke.DeleteDC(_memDc);
        }

        _memDc = default;
        _bitmap = default;
        _previous = default;
        _bits = null;
    }
}
