using Koy.Core.Dock;
using Koy.Core.Settings;

namespace Koy.Core.Tests.Settings;

/// <summary>
/// 0.3.2'den beri hiçbir dock modunun kullanmadığı klasik ayarlar (Ara / Görev görünümü / Pencere öğeleri, gösterge,
/// etiket, rozet rengi ve köşesi) kaldırıldı. Bu anahtarları taşıyan eski dosya hatasız açılmalı, öteki ayarlar korunmalı
/// ve anahtarlar ilk kayıtta dosyadan düşmeli.
/// </summary>
public sealed class RemovedDockSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "koy-removed-dock-" + Guid.NewGuid().ToString("N"));

    private static readonly string[] RemovedKeys =
    [
        "TaskbarSearch", "TaskbarShowTaskView", "TaskbarShowWidgets",
        "IndicatorStyle", "IndicatorColor", "IndicatorCustomColor", "IndicatorOnePerWindow",
        "LabelMode", "BadgeCorner", "BadgeColor", "BadgeCustomColor",
    ];

    private const string V6WithRemovedKeys = """
        {
          "Version": 6,
          "Dock": {
            "IconSize": 40,
            "BadgeStyle": "DotOnly",
            "TaskbarShowDesktopCorner": false,
            "TaskbarSearch": "IconOnly",
            "TaskbarShowTaskView": false,
            "TaskbarShowWidgets": false,
            "IndicatorStyle": "Line",
            "IndicatorColor": "Custom",
            "IndicatorCustomColor": "#FF8800",
            "IndicatorOnePerWindow": true,
            "LabelMode": "Always",
            "BadgeCorner": "BottomLeft",
            "BadgeColor": "Neutral",
            "BadgeCustomColor": "#00FF00"
          }
        }
        """;

    [Fact]
    public void Old_file_with_removed_dock_keys_loads_and_keeps_the_other_settings()
    {
        var s = SettingsFile.Load(V6WithRemovedKeys);

        Assert.Equal(40.0, s.Dock.IconSize);
        Assert.Equal(DockBadgeStyle.DotOnly, s.Dock.BadgeStyle);
        Assert.False(s.Dock.TaskbarShowDesktopCorner);
    }

    [Fact]
    public void Removed_dock_keys_are_dropped_on_the_next_save()
    {
        Directory.CreateDirectory(_dir);
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        File.WriteAllText(store.Path, V6WithRemovedKeys);

        store.Save(store.Load());

        var written = File.ReadAllText(store.Path);
        foreach (var key in RemovedKeys)
            Assert.DoesNotContain("\"" + key + "\"", written, StringComparison.Ordinal);

        var reloaded = store.Load();
        Assert.Equal(40.0, reloaded.Dock.IconSize);
        Assert.False(reloaded.Dock.TaskbarShowDesktopCorner);
    }

    [Fact]
    public void Removed_dock_settings_are_gone_from_the_model()
    {
        foreach (var key in RemovedKeys)
            Assert.Null(typeof(DockSettings).GetProperty(key));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }
}
