using System.Text.RegularExpressions;
using Koy.Core.Settings;

namespace Koy.Core.Tests.Settings;

/// <summary>
/// Koy penceresi ViewModel'inin ayar dosyasını yanlışlıkla ezmemesi. Kaydedilmeyen bir arayüz özelliği
/// <see cref="SettingsPropertyEffects.NotSaved"/>'da değilse değişimi tam <c>SaveSettings</c> tetikler; bu kurucuda,
/// <c>LoadFromSettings</c>'ten önce olursa henüz yüklenmemiş alan başlangıç değerleri diske yazılır (güncelleme
/// bulunmuşken pencere ilk açıldığında dock açılıyor, Grafit bayrakları kapanıyor, ana sayfa kartları siliniyordu).
/// Core testleri App'e bağlı olmadığından kaynak dosya metin olarak okunur.
/// </summary>
public class KoyWindowViewModelSaveGuardTests
{
    // Değişimi bilerek kaydı tetikleyen sayaçlar: koleksiyon (sekme sırası, kartlar, arama kaynakları, tepsi) değişti demek.
    private static readonly HashSet<string> SaveTriggers = new(StringComparer.Ordinal)
    {
        "NotchTabOrderVersion", "HomeCardOrderVersion", "SearchSourcesVersion", "DockTrayAppsVersion",
    };

    // Hiçbir yerde atanmayan eski Ekranlar yer tutucuları (sayfa DisplaysViewModel'i kullanır); değişmedikleri için kayıt tetiklemez.
    private static readonly HashSet<string> UnusedPlaceholders = new(StringComparer.Ordinal)
    {
        "Screen1Notch", "Screen1Dock", "Screen1WindowsOnly", "NewScreenDefault",
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Koy.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Depo kökü (Koy.slnx) bulunamadı.");
    }

    private static string Source() =>
        File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "Features", "Settings", "KoyWindowViewModel.cs"));

    private static string MethodBody(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{signature} bulunamadı");
        var open = source.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0)
                return source[open..(i + 1)];
        }
        throw new InvalidOperationException($"{signature} gövdesi kapanmıyor");
    }

    [Theory]
    [InlineData("HasAvailableUpdate")]
    [InlineData("AvailableVersionText")]
    [InlineData("IsUpdateOverlayOpen")]
    [InlineData("IsDownloadingUpdate")]
    [InlineData("DownloadProgress")]
    [InlineData("UpdateErrorText")]
    [InlineData("UpdateModalTitleText")]
    [InlineData("UpdateModalIntroText")]
    [InlineData("IsWhatsNewOverlayOpen")]
    [InlineData("WhatsNewTitleText")]
    [InlineData("NotificationsPermissionMissing")]
    public void Update_and_overlay_state_is_never_saved(string name) =>
        Assert.False(SettingsPropertyEffects.IsSaved(name), $"{name} kaydı tetikliyor");

    [Fact]
    public void Constructor_loads_settings_before_touching_any_observable_state()
    {
        var ctor = MethodBody(Source(), "public KoyWindowViewModel(SettingsStore? store");
        var load = ctor.IndexOf("LoadFromSettings();", StringComparison.Ordinal);
        var update = ctor.IndexOf("OnUpdateStatusChanged();", StringComparison.Ordinal);
        Assert.True(load >= 0, "kurucu LoadFromSettings çağırmıyor");
        Assert.True(update < 0 || update > load, "OnUpdateStatusChanged, LoadFromSettings'ten önce çağrılıyor");
    }

    [Fact]
    public void Every_observable_property_is_either_written_to_settings_or_marked_not_saved()
    {
        var source = Source();
        var save = MethodBody(source, "public void SaveSettings()");
        var fields = Regex.Matches(source, @"\[ObservableProperty\][^;]*?private\s+[\w<>?,\s\.\[\]]+?\s+_(\w+)\s*[=;]", RegexOptions.Singleline)
            .Select(m => char.ToUpperInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value[1..])
            .ToList();
        Assert.NotEmpty(fields);

        var leaking = fields
            .Where(name => SettingsPropertyEffects.IsSaved(name))
            .Where(name => !Regex.IsMatch(save, $@"\b{name}\b"))
            .Where(name => !SaveTriggers.Contains(name) && !UnusedPlaceholders.Contains(name))
            .ToList();
        Assert.True(leaking.Count == 0,
            "Ayara yazılmadığı hâlde kayıt tetikleyen özellikler (NotSaved'a ekleyin): " + string.Join(", ", leaking));
    }
}
