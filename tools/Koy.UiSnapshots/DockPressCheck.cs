using Koy.App.Features.Dock;
using Koy.Core.Dock;

namespace Koy.UiSnapshots;

/// <summary>Dockbar sahnesindeki basılı kareyi gerçek fare geri bildirimi yoluyla hazırlar.</summary>
internal static class DockPressCheck
{
    public static void Run(DockViewModel dock, DockEntryViewModel entry)
    {
        Settle(dock);
        var reduced = dock.ReduceMotion;
        dock.ReduceMotion = true;
        dock.SetEntryPressed(entry, true);
        if (dock.IsAnimating || entry.PressScale != 1 || entry.PressOpacity != DockPress.PressedOpacity)
            throw new InvalidOperationException("Hareket azaltıldığında yalnız opaklık anında değişmeli.");
        dock.SetEntryPressed(entry, false);
        if (dock.IsAnimating || entry.PressOpacity != 1)
            throw new InvalidOperationException("Hareket azaltıldığında bırakma kare döngüsü başlatmamalı.");
        dock.ReduceMotion = reduced;

        if (!reduced)
        {
            dock.SetEntryPressed(entry, true);
            dock.SetEntryPressed(entry, false);
            dock.UpdateSprings(1.0 / 60);
            if (entry.PressScale >= 1 || entry.PressOpacity >= 1)
                throw new InvalidOperationException("İki kare arasındaki kısa tıklama görünür olmalı.");
            var scale = entry.PressScale;
            var opacity = entry.PressOpacity;
            var frames = 1 + Settle(dock);
            if (entry.PressScale != 1 || entry.PressOpacity != 1)
                throw new InvalidOperationException("Tıklama sonrası simge normale dönmedi.");
            Console.WriteLine($"Dock {entry.Id} kısa tıklama (60 Hz): ilk kare {scale:P1}, opaklık {opacity:P1}, duruş {frames} kare.");
        }

        dock.SetEntryPressed(entry, true);
        Settle(dock);
        if (entry.PressScale != (reduced ? 1 : DockPress.PressedScale) || entry.PressOpacity != DockPress.PressedOpacity)
            throw new InvalidOperationException("Basılı simge beklenen görünüme ulaşmadı.");
    }

    private static int Settle(DockViewModel dock)
    {
        var frames = 0;
        while (dock.IsAnimating && frames < 60)
        {
            dock.UpdateSprings(1.0 / 60);
            frames++;
        }
        if (dock.IsAnimating)
            throw new InvalidOperationException("Dock kare döngüsü durmadı.");
        return frames;
    }
}
