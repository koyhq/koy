namespace Koy.Core.Settings;

/// <summary>
/// İlk kurulum sihirbazı tamamlanmadan (ör. X ile kapatılınca) uygulamanın kullanıcının görev çubuğuna dokunmaması için
/// güvenli varsayılanlar. Yalnız bellekteki ayara uygulanır, diske yazılmaz: sihirbaz bir sonraki açılışta yeniden çıkar.
/// </summary>
public static class FirstRunPolicy
{
    public static AppSettings ApplySafeDefaultsIfIncomplete(AppSettings settings)
    {
        if (settings.General.FirstRunCompleted)
            return settings;

        // Dock görev çubuğunu gizler (AGENTS.md #12); kullanıcı henüz seçim yapmadığı için kapalı kalır.
        return settings with { Dock = settings.Dock with { Enabled = false, HideWindowsTaskbar = false } };
    }

    /// <summary>
    /// "Ayarları sıfırla" için varsayılan ayarlar. Kurulum sihirbazı zaten tamamlandığından
    /// <see cref="AppSettings.FirstRunCompleted"/> korunur; yoksa sıfırlama sihirbazı yeniden açardı. Son görülen sürüm
    /// korunur ("Neler geldi" yeniden çıkmasın). Dock açık/kapalı ve görev çubuğunu gizleme de korunur: dock'u kapalı tutan
    /// kullanıcıda sıfırlama dock'u açıp Windows görev çubuğunu gizlemesin (AGENTS #7, #12; sayfa sıfırlaması da korur).
    /// </summary>
    public static AppSettings CreateReset(AppSettings current) => new()
    {
        General = new GeneralSettings
        {
            FirstRunCompleted = current.General.FirstRunCompleted,
            LastSeenVersion = current.General.LastSeenVersion,
        },
        Dock = new DockSettings { Enabled = current.Dock.Enabled, HideWindowsTaskbar = current.Dock.HideWindowsTaskbar },
    };
}
