using Koy.Core.SystemStats;

namespace Koy.Core.Tests;

public class MemoryCleanPolicyTests
{
    private const int Own = 100;
    private const long Mb = 1024 * 1024;

    private static MemoryCleanProcess P(int pid, string name, int parent = 1, int session = 1, long mb = 200, bool working = false) =>
        new(pid, parent, name, session, mb * Mb, working);

    private static IReadOnlyList<int> Select(int[] busy, params MemoryCleanProcess[] others) =>
        MemoryCleanPolicy.SelectTargets([P(Own, "Koy"), .. others], busy, Own);

    [Fact]
    public void ArkaPlandakiUygulamaSecilir() =>
        Assert.Equal([5], Select([], P(5, "Discord")));

    [Fact]
    public void KoyVeGozcuSecilmez() =>
        Assert.Empty(Select([], P(6, "Koy.Watchdog"), P(7, "Koy")));

    [Theory]
    [InlineData("explorer")]
    [InlineData("dwm")]
    [InlineData("TextInputHost")]
    [InlineData("audiodg")]
    [InlineData("searchhost")]
    [InlineData("ApplicationFrameHost")]
    [InlineData("Narrator")]
    [InlineData("vmware-vmx")]
    public void KabukVeSistemSurecleriSecilmez(string name) =>
        Assert.Empty(Select([], P(5, name)));

    [Fact]
    public void BaskaOturumVeKucukSurecSecilmez() =>
        Assert.Empty(Select([], P(5, "Discord", session: 2), P(6, "kucuk", mb: 15)));

    [Fact]
    public void TamSinirdakiSurecSecilir() =>
        Assert.Equal([5], Select([], P(5, "Discord", mb: 16)));

    [Fact]
    public void OnPlandakiUygulamaAyniAdliSurecleriyleAtlanir() =>
        Assert.Equal([9], Select([5], P(5, "chrome"), P(6, "chrome", parent: 5), P(7, "Chrome"), P(9, "Discord")));

    [Fact]
    public void OnPlandakininAltSurecleriZincirBoyuncaAtlanir() =>
        Assert.Equal([9], Select([5], P(5, "Teams"), P(6, "msedgewebview2", parent: 5), P(7, "yardimci", parent: 6), P(9, "Discord")));

    [Fact]
    public void SesiAltSureciCalanUygulamaninKendisiDeAtlanir() =>
        Assert.Equal([9], Select([7], P(5, "ms-teams", parent: 4), P(4, "explorer"), P(7, "msedgewebview2", parent: 5), P(9, "Discord", parent: 4)));

    [Fact]
    public void CalisanIsAtlanir() =>
        Assert.Equal([6], Select([], P(5, "ffmpeg", working: true), P(6, "Discord")));

    [Theory]
    [InlineData(50, 500, true)]
    [InlineData(25, 500, true)]
    [InlineData(10, 500, false)]
    [InlineData(10, 0, false)]
    public void CalismaEsigiGecenSureyeGoredir(int cpuMs, int elapsedMs, bool working) =>
        Assert.Equal(working, MemoryCleanPolicy.IsWorking(TimeSpan.FromMilliseconds(cpuMs), TimeSpan.FromMilliseconds(elapsedMs)));

    [Fact]
    public void BilinmeyenMesgulKimlikSecimiEtkilemez() =>
        Assert.Equal([5], Select([0, 999], P(5, "Discord")));

    [Fact]
    public void KendiSureciAdiFarkliOlsaDaSecilmez() =>
        Assert.Empty(MemoryCleanPolicy.SelectTargets([P(Own, "baska-ad")], [], Own));

    [Fact]
    public void KabukOnPlandaykenOndanBaslatilanlarYineSecilir() =>
        Assert.Equal([6], Select([5], P(5, "explorer"), P(6, "Discord", parent: 5)));

    [Fact]
    public void KoydanBaslatilanUygulamaSecilir() =>
        Assert.Equal([6], Select([Own], P(6, "Discord", parent: Own)));

    [Fact]
    public void DonguluEbeveynZinciriTakilmaz() =>
        Assert.Empty(Select([5], P(5, "a", parent: 6), P(6, "b", parent: 5)));

    [Fact]
    public void KendiSureciBilinmiyorsaHicbirSeySecilmez() =>
        Assert.Empty(MemoryCleanPolicy.SelectTargets([P(5, "Discord")], [], Own));

    // (kullanılabilir, commit) önce → sonra, boşaltılan toplam (MB).
    [Theory]
    [InlineData(1000, 5000, 1200, 5000, 800, 200, true)]
    [InlineData(1000, 5000, 1050, 5000, 800, 50, true)]
    [InlineData(1000, 5000, 1049, 5000, 800, 49, false)]
    [InlineData(1000, 5000, 900, 5000, 800, 0, false)]
    // Başka uygulama bellek bıraktı (24 Aralık ölçümü: boşaltma yokken +102 MB, commit -88 MB).
    [InlineData(1000, 5000, 1102, 4912, 800, 14, false)]
    [InlineData(1000, 5000, 1500, 4800, 800, 300, true)]
    // Commit'in artması kazanca eklenmez.
    [InlineData(1000, 5000, 1100, 5400, 800, 100, true)]
    // Kazanç boşaltılandan büyük olamaz.
    [InlineData(1000, 5000, 1300, 5000, 120, 120, true)]
    [InlineData(1000, 5000, 1300, 5000, 0, 0, false)]
    public void SonucYalnizTemizliginKazanciniGosterir(
        long before, long commitBefore, long after, long commitAfter, long trimmed, long freed, bool noticeable)
    {
        var result = new MemoryCleanResult(new(before * Mb, commitBefore * Mb), new(after * Mb, commitAfter * Mb), trimmed * Mb);
        Assert.Equal(freed * Mb, result.FreedBytes);
        Assert.Equal(noticeable, result.IsNoticeable);
    }
}
