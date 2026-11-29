#pragma warning disable CA1305, CA1806, CA1861
using System.Runtime.InteropServices;

namespace Koy.UiSnapshots;

/// <summary>
/// Teşhis: bir iş parçacığını askıya alıp yığınını çözer (RtlVirtualUnwind), adresleri modül + en yakın dışa aktarım adına
/// eşler. Hata ayıklayıcı olmadan yerel iş parçacığının (WPF çizim, coreclr) nerede vakit harcadığını görmek için.
/// </summary>
internal static unsafe class ThreadSampler
{
    [DllImport("kernel32.dll")] private static extern nint OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll")] private static extern uint SuspendThread(nint h);
    [DllImport("kernel32.dll")] private static extern uint ResumeThread(nint h);
    [DllImport("kernel32.dll")] private static extern bool GetThreadContext(nint h, void* ctx);
    [DllImport("kernel32.dll")] private static extern nint RtlLookupFunctionEntry(ulong pc, out ulong imageBase, nint history);
    [DllImport("kernel32.dll")] private static extern nint RtlVirtualUnwind(uint type, ulong imageBase, ulong pc, nint entry, void* ctx, out nint handlerData, out ulong establisher, nint ptrs);

    private sealed record Module(string Name, long Base, long Size, (int Rva, string Name)[] Exports);

    public static Dictionary<string, int> Sample(int threadId, TimeSpan duration, int depth, Func<bool>? active = null)
    {
        var modules = LoadModules();
        var counts = new Dictionary<string, int>();
        var h = OpenThread(0x0002 | 0x0008 | 0x0040, false, (uint)threadId);
        if (h == 0)
            return counts;
        var ctx = (byte*)NativeMemory.AlignedAlloc(0x4D0, 16);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            while (sw.Elapsed < duration)
            {
                Thread.Sleep(1);
                if (active is not null && !active())
                    continue;
                var frames = new List<string>();
                SuspendThread(h);
                try
                {
                    new Span<byte>(ctx, 0x4D0).Clear();
                    *(uint*)(ctx + 0x30) = 0x10000B; // CONTEXT_FULL (AMD64)
                    if (!GetThreadContext(h, ctx))
                        continue;
                    for (var i = 0; i < depth; i++)
                    {
                        var rip = *(ulong*)(ctx + 0xF8);
                        if (rip == 0)
                            break;
                        frames.Add(Name(modules, (long)rip));
                        var entry = RtlLookupFunctionEntry(rip, out var image, 0);
                        if (entry == 0)
                        {
                            var rsp = *(ulong*)(ctx + 0x98);
                            *(ulong*)(ctx + 0xF8) = *(ulong*)rsp;
                            *(ulong*)(ctx + 0x98) = rsp + 8;
                        }
                        else
                        {
                            RtlVirtualUnwind(0, image, rip, entry, ctx, out _, out _, 0);
                        }
                    }
                }
                catch
                {
                    // Bozuk yığın: örneği at.
                }
                finally
                {
                    ResumeThread(h);
                }

                var key = string.Join(" < ", frames);
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }
        finally
        {
            NativeMemory.AlignedFree(ctx);
            CloseHandle(h);
        }
        return counts;
    }

    public static string Report(int[] ids, Func<int, string> label, Func<bool> active)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var id in ids)
        {
            var counts = Sample(id, TimeSpan.FromSeconds(10), 40, active);
            var total = Math.Max(1, counts.Values.Sum());
            sb.AppendLine($"=== 0x{id:X} {label(id)} samples={total}");
            foreach (var depth in new[] { 1, 3, 8, 40 })
            {
                sb.AppendLine($"--- depth {depth}");
                foreach (var g in counts.GroupBy(x => string.Join(" < ", x.Key.Split(" < ").Take(depth))).Select(g => (g.Key, N: g.Sum(x => x.Value))).OrderByDescending(x => x.N).Take(depth == 40 ? 12 : 20))
                    sb.AppendLine($"{g.N * 100.0 / total,5:F1}% {g.Key}");
            }
        }
        return sb.ToString();
    }

    private static string Name(List<Module> modules, long addr)
    {
        foreach (var m in modules)
        {
            if (addr < m.Base || addr >= m.Base + m.Size)
                continue;
            var rva = (int)(addr - m.Base);
            var best = (Rva: -1, Name: "");
            foreach (var e in m.Exports)
                if (e.Rva <= rva && e.Rva > best.Rva)
                    best = e;
            return best.Rva >= 0 && rva - best.Rva < 0x4000
                ? $"{m.Name}!{best.Name}+0x{rva - best.Rva:X}"
                : $"{m.Name}+0x{rva:X}";
        }
        return $"0x{addr:X}";
    }

    private static List<Module> LoadModules()
    {
        var list = new List<Module>();
        foreach (System.Diagnostics.ProcessModule pm in System.Diagnostics.Process.GetCurrentProcess().Modules)
        {
            var b = (byte*)pm.BaseAddress;
            var exports = new List<(int, string)>();
            try
            {
                var nt = b + *(int*)(b + 0x3C);
                var opt = nt + 24;
                if (*(ushort*)opt == 0x20B)
                {
                    var dirRva = *(int*)(opt + 112);
                    if (dirRva != 0)
                    {
                        var dir = b + dirRva;
                        var nNames = *(int*)(dir + 24);
                        var funcs = (int*)(b + *(int*)(dir + 28));
                        var names = (int*)(b + *(int*)(dir + 32));
                        var ords = (ushort*)(b + *(int*)(dir + 36));
                        for (var i = 0; i < nNames; i++)
                            exports.Add((funcs[ords[i]], Marshal.PtrToStringAnsi((nint)(b + names[i])) ?? "?"));
                    }
                }
            }
            catch
            {
                // Dışa aktarım okunamadı: yalnız modül adı.
            }
            list.Add(new Module(pm.ModuleName, (long)pm.BaseAddress, pm.ModuleMemorySize, exports.ToArray()));
        }
        return list;
    }
}
