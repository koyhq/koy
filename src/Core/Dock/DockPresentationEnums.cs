namespace Koy.Core.Dock;

// Bu dosyadaki enum adları settings.json'a yazılır: yayımlandıktan sonra ADLARI DEĞİŞTİRİLMEZ (yalnız yeni değer eklenir).

/// <summary>Rozet biçimi: sayı (1–9, 9'dan büyükse 9+) ya da yalnız nokta.</summary>
public enum DockBadgeStyle
{
    Number,
    DotOnly
}

/// <summary>Dock'un gizliyken yeniden çıkma tetikleyicisi.</summary>
public enum DockRevealTrigger
{
    /// <summary>Fare alt kenara değer değmez (gecikme yok).</summary>
    EdgeTouch,

    /// <summary>Fare alt kenarda <c>RevealDelayMs</c> kadar durunca (bugünkü davranış, varsayılan).</summary>
    EdgeHold,

    /// <summary>Yalnız kısayol; kenar hareketi dock'u açmaz.</summary>
    ShortcutOnly
}
