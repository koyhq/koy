using Koy.Core.Shell;

namespace Koy.Core.SystemStats;

/// <summary>Görünürlük kararı için bir pencere (fiziksel piksel).</summary>
/// <param name="IsFloating">Her zaman üstte, araç ya da saydam olabilen pencere: görünürse korunur ama arkasını örtmüş sayılmaz.</param>
public readonly record struct MemoryCleanWindow(int Pid, WindowRect Bounds, bool IsFloating = false, bool IsMinimized = false);

/// <summary>"RAM temizle" hangi uygulamaları ekranda görünüyor sayar (saf mantık).</summary>
public static class MemoryCleanVisibility
{
    /// <summary>Herhangi bir ekranda bir parçası görünen pencerelerin süreçleri.</summary>
    /// <param name="topToBottom">Pencereler, en üstteki önce.</param>
    /// <param name="screens">Ekranların çalışma alanları. Boşsa (okunamadı) simge durumunda olmayan her pencere görünür sayılır.</param>
    public static IReadOnlySet<int> VisiblePids(IEnumerable<MemoryCleanWindow> topToBottom, IReadOnlyCollection<WindowRect> screens)
    {
        var result = new HashSet<int>();
        // Ekranların henüz hiçbir pencerenin örtmediği parçaları.
        var open = screens.ToList();
        foreach (var window in topToBottom)
        {
            if (window.IsMinimized || window.Bounds.IsEmpty)
                continue;

            if (screens.Count > 0 && !open.Exists(window.Bounds.Intersects))
                continue;

            result.Add(window.Pid);
            if (!window.IsFloating)
                open = open.SelectMany(part => Subtract(part, window.Bounds)).ToList();
        }

        return result;
    }

    private static IEnumerable<WindowRect> Subtract(WindowRect part, WindowRect cover)
    {
        if (!part.Intersects(cover))
            return [part];

        var top = Math.Max(part.Top, cover.Top);
        var bottom = Math.Min(part.Bottom, cover.Bottom);
        WindowRect[] rest =
        [
            new(part.Left, part.Top, part.Right, top),
            new(part.Left, bottom, part.Right, part.Bottom),
            new(part.Left, top, cover.Left, bottom),
            new(cover.Right, top, part.Right, bottom)
        ];
        return rest.Where(r => !r.IsEmpty);
    }
}
