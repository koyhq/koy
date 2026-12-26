using Koy.Core.Shell;

namespace Koy.Core.SystemStats;

/// <summary>Temizlik kararı için bir süreç: kimlik, ebeveyn, uzantısız ad, oturum ve çalışma kümesi.</summary>
/// <param name="IsWorking">Tarama sırasında işlemciyi kullanıyordu (render, derleme, dışa aktarma).</param>
public readonly record struct MemoryCleanProcess(int Pid, int ParentPid, string Name, int SessionId, long WorkingSetBytes, bool IsWorking = false);

/// <summary>Bir andaki kullanılabilir fiziksel bellek ve sistemin ayırdığı toplam bellek (commit).</summary>
public readonly record struct MemoryReading(long AvailableBytes, long CommittedBytes);

/// <summary>Temizliğin sonucu.</summary>
/// <param name="TrimmedBytes">Boşaltılan çalışma kümelerinin toplamı; kazanç bundan büyük olamaz.</param>
public sealed record MemoryCleanResult(MemoryReading Before, MemoryReading After, long TrimmedBytes)
{
    /// <summary>Bundan küçük fark ölçüm gürültüsüdür; kazanç diye gösterilmez.</summary>
    public const long NoticeableBytes = 50L * 1024 * 1024;

    /// <summary>
    /// Kullanılabilir bellekteki artış. Çalışma kümesini boşaltmak commit'i değiştirmez; commit düştüyse o kadarını
    /// arada bellek bırakan başka uygulamalar açmıştır ve sayılmaz.
    /// </summary>
    public long FreedBytes
    {
        get
        {
            var gained = After.AvailableBytes - Before.AvailableBytes;
            var releasedByOthers = Math.Max(0, Before.CommittedBytes - After.CommittedBytes);
            return Math.Clamp(gained - releasedByOthers, 0, Math.Max(0, TrimmedBytes));
        }
    }

    public bool IsNoticeable => FreedBytes >= NoticeableBytes;
}

/// <summary>
/// "RAM temizle" düğmesi: arka plandaki uygulamaların çalışma kümesini boşaltır. Yalnız kullanıcı basınca çalışır,
/// zamanlayıcısı ve yönetici yetkisi yoktur. Etki geçicidir: uygulama kullanılınca belleğini geri alır.
/// </summary>
public interface IMemoryCleaner
{
    /// <summary>Temizler ve sonucu ölçer (birkaç saniye). Temizlik sürüyorsa onun sonucunu verir; yapılamazsa null.</summary>
    Task<MemoryCleanResult?> CleanAsync();
}

/// <summary>Hangi süreçlerin çalışma kümesi boşaltılır (saf mantık).</summary>
public static class MemoryCleanPolicy
{
    /// <summary>Küçük süreçler atlanır: kazanç yok, geri yükleme maliyeti var.</summary>
    public const long MinWorkingSetBytes = 16L * 1024 * 1024;

    /// <summary>Bir çekirdeğin bu payından fazlasını kullanan süreç çalışıyor sayılır; boşaltmak işi yavaşlatır.</summary>
    public const double WorkingCpuShare = 0.05;

    public static bool IsWorking(TimeSpan cpuTime, TimeSpan elapsed) =>
        elapsed > TimeSpan.Zero && cpuTime.TotalSeconds / elapsed.TotalSeconds >= WorkingCpuShare;

    // Boşaltılınca masaüstü, yazma ya da ses anında takılır. ProcessTerminationPolicy'nin listesine ek.
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase)
    {
        "SearchHost",
        "StartMenuExperienceHost",
        "ShellExperienceHost",
        "ShellHost",
        "sihost",
        "TextInputHost",
        "ctfmon",
        "audiodg",
        "Taskmgr",
        "Koy",
        "Koy.Watchdog",
        // Ekran okuyucu, büyüteç, ekran klavyesi: gecikme kullanıcıyı doğrudan etkiler.
        "Narrator",
        "nvda",
        "jfw",
        "Magnify",
        "osk",
        // Sanal makine: bellek konuk sistemindir, boşaltınca konuk takılır.
        "vmware-vmx",
        "VirtualBoxVM",
        "vmmem",
        "vmmemWSL",
        "vmwp",
        "qemu-system-x86_64"
    };

    /// <param name="busyPids">Ekranda görünen pencerelerin ve ses kullanan uygulamaların süreçleri; aileleriyle birlikte atlanır.</param>
    /// <param name="ownPid">Koy'un kendisi: kendi belleğini küçük göstermesi yasak.</param>
    public static IReadOnlyList<int> SelectTargets(IReadOnlyCollection<MemoryCleanProcess> processes, IReadOnlyCollection<int> busyPids, int ownPid)
    {
        var own = processes.FirstOrDefault(p => p.Pid == ownPid);
        if (own.Pid != ownPid)
            return [];

        var busy = BusyFamily(processes, busyPids, ownPid);
        return processes
            .Where(p => p.SessionId == own.SessionId
                        && p.WorkingSetBytes >= MinWorkingSetBytes
                        && !p.IsWorking
                        && !busy.Contains(p.Pid)
                        && !IsSystem(p, ownPid))
            .Select(p => p.Pid)
            .ToList();
    }

    // Tarayıcı ve Electron uygulamaları çok süreçlidir: pencerenin süreci tek başına yetmez. Aynı adlı süreçler, alt
    // süreçler (WebView2, terminalde çalışan iş) ve üst süreçler (sesi WebView2 alt süreci çalan uygulama) de atlanır. Kabuk ve Koy genişletilmez: neredeyse
    // her uygulama onların alt sürecidir, düğme hiçbir şey yapmazdı.
    private static HashSet<int> BusyFamily(IReadOnlyCollection<MemoryCleanProcess> processes, IReadOnlyCollection<int> busyPids, int ownPid)
    {
        var seeds = processes.Where(p => busyPids.Contains(p.Pid) && !IsSystem(p, ownPid)).ToList();
        var names = seeds.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var family = new HashSet<int>();
        var queue = new Queue<int>(processes.Where(p => names.Contains(p.Name)).Select(p => p.Pid));
        var children = processes.ToLookup(p => p.ParentPid, p => p.Pid);
        while (queue.TryDequeue(out var pid))
        {
            if (!family.Add(pid))
                continue;
            foreach (var child in children[pid])
                queue.Enqueue(child);
        }

        var byPid = processes.ToDictionary(p => p.Pid);
        foreach (var seed in seeds)
        {
            // Bozuk (döngülü) zincirde takılmasın diye uzunluk sınırlı.
            var parent = seed.ParentPid;
            for (var depth = 0; depth < 16 && byPid.TryGetValue(parent, out var p) && !IsSystem(p, ownPid); depth++)
            {
                family.Add(p.Pid);
                parent = p.ParentPid;
            }
        }

        return family;
    }

    private static bool IsSystem(MemoryCleanProcess p, int ownPid) =>
        !ProcessTerminationPolicy.CanTerminate(p.Pid, p.Name, ownPid) || Skipped.Contains(p.Name);
}
