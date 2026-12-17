namespace Koy.Core.Settings;

/// <summary>Kurulum yalnız seçilen düzeni ve dili yazar. Konum ve görev çubuğu tercihleri korunur.</summary>
public static class SetupLayout
{
    public static AppSettings Apply(AppSettings settings, int layout, string language, string version)
    {
        if (layout is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(layout));

        return settings with
        {
            General = settings.General with { FirstRunCompleted = true, LastSeenVersion = version, Language = language },
            Notch = settings.Notch with { Enabled = layout is 0 or 1 },
            Dock = settings.Dock with { Enabled = layout is 0 or 2 }
        };
    }
}
