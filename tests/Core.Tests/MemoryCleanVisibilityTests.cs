using Koy.Core.Shell;
using Koy.Core.SystemStats;

namespace Koy.Core.Tests;

public class MemoryCleanVisibilityTests
{
    private static readonly WindowRect Sol = new(0, 0, 1920, 1040);
    private static readonly WindowRect Sag = new(1920, 0, 3840, 1040);

    private static MemoryCleanWindow W(int pid, int left, int top, int right, int bottom, bool floating = false, bool minimized = false) =>
        new(pid, new WindowRect(left, top, right, bottom), floating, minimized);

    // Pencereler üstten alta verilir.
    private static int[] Visible(params MemoryCleanWindow[] windows) =>
        [.. MemoryCleanVisibility.VisiblePids(windows, [Sol, Sag]).Order()];

    [Fact]
    public void YanYanaPencerelerinIkisiDeGorunur() =>
        Assert.Equal([1, 2], Visible(W(1, 0, 0, 960, 1040), W(2, 960, 0, 1920, 1040)));

    [Fact]
    public void KucukPencereninArkasindakiBuyukPencereGorunur() =>
        Assert.Equal([1, 2], Visible(W(1, 500, 100, 800, 800), W(2, 0, 0, 1920, 1040)));

    // Örtülmeyen parça altta, üstte ya da solda kalabilir.
    [Theory]
    [InlineData(0, 0, 1920, 520)]
    [InlineData(0, 520, 1920, 1040)]
    [InlineData(960, 0, 1920, 1040)]
    public void OrtulmeyenParcasiKalanPencereGorunur(int left, int top, int right, int bottom) =>
        Assert.Equal([1, 2], Visible(W(1, left, top, right, bottom), W(2, 0, 0, 1920, 1040)));

    [Fact]
    public void TamOrtulenPencereGorunmez() =>
        Assert.Equal([1], Visible(W(1, 0, 0, 1920, 1040), W(2, 100, 100, 900, 900), W(3, 0, 0, 1920, 1040)));

    [Fact]
    public void IkiPencereninBirlikteOrttuguPencereGorunmez() =>
        Assert.Equal([1, 2], Visible(W(1, 0, 0, 960, 1040), W(2, 960, 0, 1920, 1040), W(3, 400, 100, 1500, 900)));

    [Fact]
    public void ArkadakininKenariGorunuyorsaKorunur() =>
        Assert.Equal([1, 2], Visible(W(1, 0, 0, 1500, 1040), W(2, 400, 100, 1700, 900)));

    [Fact]
    public void HerEkranKendiPenceresiyleOrtulur() =>
        Assert.Equal([1, 2], Visible(W(1, 0, 0, 1920, 1040), W(2, 1920, 0, 3840, 1040), W(3, 100, 100, 900, 900), W(4, 2000, 100, 2900, 900)));

    [Fact]
    public void IkiEkranaYayilanPencereBirEkrandaOrtulseDeGorunur() =>
        Assert.Equal([1, 2], Visible(W(1, 0, 0, 1920, 1040), W(2, 1000, 100, 2300, 900)));

    [Fact]
    public void SimgeDurumundakiPencereNeGorunurNeOrter() =>
        Assert.Equal([2], Visible(W(1, 0, 0, 1920, 1040, minimized: true), W(2, 0, 0, 1920, 1040)));

    [Fact]
    public void YuzenPencereGorunurAmaArkasiniOrtmez() =>
        Assert.Equal([1, 2], Visible(W(1, 0, 0, 1920, 1040, floating: true), W(2, 0, 0, 1920, 1040), W(3, 100, 100, 900, 900)));

    [Fact]
    public void OrtulenYuzenPencereGorunmez() =>
        Assert.Equal([1], Visible(W(1, 0, 0, 1920, 1040), W(2, 100, 100, 400, 400, floating: true)));

    [Fact]
    public void EkranDisindakiPencereGorunmez() =>
        Assert.Equal([1], Visible(W(1, 100, 100, 900, 900), W(2, -32000, -32000, -31840, -31972), W(3, 5000, 0, 5500, 500)));

    [Fact]
    public void SifirBoyutluPencereGorunmez() =>
        Assert.Equal([1], Visible(W(2, 500, 500, 500, 500), W(1, 0, 0, 1920, 1040)));

    // Ekran listesi okunamazsa düğme görünen uygulamayı boşaltmasın.
    [Fact]
    public void EkranBilinmiyorsaButunPencerelerKorunur() =>
        Assert.Equal([1, 2], [.. MemoryCleanVisibility.VisiblePids([W(1, 0, 0, 1920, 1040), W(2, 0, 0, 1920, 1040), W(3, 0, 0, 9, 9, minimized: true)], []).Order()]);
}
