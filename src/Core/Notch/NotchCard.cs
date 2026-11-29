namespace Koy.Core.Notch;

/// <summary>Çentik kartının içerik türü. Kart yüzeyi türden bağımsızdır; yeni tür eklemek yeni kart modeli gerektirmez.</summary>
public enum NotchCardKind
{
    Update,
    Notification,
    /// <summary>Saatli odak görevinin vakti geldi; birincil düğme "Tamamla".</summary>
    TaskReminder,
    Screenshot
}

/// <summary>
/// Çentikte HUD'dan (260×40) büyük, düğmeli kartın içeriği. Güncelleme kartı ve (sonraki pakette) Windows bildirimleri
/// aynı kartı kullanır. Metinler çağıran tarafından çevrilmiş olarak verilir (Core resx'e erişemez).
/// </summary>
/// <param name="PrimaryActionLabel">Birincil düğmenin yazısı; boşsa düğme gösterilmez.</param>
/// <param name="AppName">Bildirimi gönderen uygulama; güncellemede boş.</param>
/// <param name="Icon">Bildirim için uygulama simgesi (kodlanmış resim); güncellemede null.</param>
/// <param name="SecondaryActionLabel">İkinci (yazı) eylemin yazısı; boşsa gösterilmez.</param>
/// <param name="TertiaryActionLabel">Üçüncü (yazı) eylemin yazısı; boşsa gösterilmez.</param>
/// <param name="ThumbnailPath">Ekran görüntüsü kartında küçük resmin dosya yolu; görünüm küçük çözer, tam resmi tutmaz.</param>
/// <param name="Header">Başlığın üstündeki küçük satır (bildirimde "UYGULAMA · şimdi"); boşsa satır gösterilmez.</param>
public sealed record NotchCard(
    NotchCardKind Kind,
    string Title,
    string Subtitle,
    string PrimaryActionLabel = "",
    string AppName = "",
    DateTimeOffset? Timestamp = null,
    byte[]? Icon = null,
    string Header = "",
    byte[]? FallbackIcon = null,
    string SecondaryActionLabel = "",
    string TertiaryActionLabel = "",
    string ThumbnailPath = "")
{
    public bool HasPrimaryAction => !string.IsNullOrEmpty(PrimaryActionLabel);
    public bool HasSecondaryActions => !string.IsNullOrEmpty(SecondaryActionLabel) || !string.IsNullOrEmpty(TertiaryActionLabel);
    public bool HasThumbnail => !string.IsNullOrEmpty(ThumbnailPath);
    public bool HasHeader => !string.IsNullOrEmpty(Header);
    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);
}
