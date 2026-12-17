using Koy.Core.Media;

namespace Koy.Core.Tests.Media;

public class PlayheadClockTests
{
    private static TimeSpan S(double value) => TimeSpan.FromSeconds(value);

    [Fact]
    public void FractionAt_HerKaredeGercekZamaniIzler()
    {
        var clock = new PlayheadClock();
        clock.Synchronize(S(25), S(100), true, S(10));
        for (var frame = 1; frame <= 240; frame++)
        {
            var elapsed = frame / 120.0;
            Assert.Equal((25 + elapsed) / 100, clock.FractionAt(S(10 + elapsed)), 8);
        }
        Assert.Equal(0.755, clock.FractionAt(S(60.5)), 10);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(21.2)]
    public void Synchronize_KucukSapmadaAtlamadanVeGeriGitmedenDuzeltir(double report)
    {
        var clock = new PlayheadClock();
        clock.Synchronize(S(20), S(100), true, S(0));
        clock.Synchronize(S(report), S(100), true, S(1));
        Assert.Equal(0.21, clock.FractionAt(S(1)), 10);
        Assert.True(clock.FractionAt(S(1.01)) > clock.FractionAt(S(1)));
        Assert.Equal((report + 2) / 100, clock.FractionAt(S(3)), 10);
    }

    [Fact]
    public void SetPlaying_DuraklamaAnindakiKesriTutupOradanDevamEder()
    {
        var clock = new PlayheadClock();
        clock.Synchronize(S(10), S(100), true, S(0));
        clock.SetPlaying(false, S(0.375));
        Assert.Equal(0.10375, clock.FractionAt(S(30)), 10);
        clock.SetPlaying(true, S(30));
        Assert.Equal(0.105, clock.FractionAt(S(30.125)), 10);
    }

    [Fact]
    public void Synchronize_SarmaParcaDegisimiVeCanliAnindaYansir()
    {
        var clock = new PlayheadClock();
        clock.Synchronize(S(10), S(100), true, S(0));
        clock.Synchronize(S(10.5), S(100), true, S(1), jump: true);
        Assert.Equal(0.105, clock.FractionAt(S(1)), 10);
        clock.Synchronize(S(90), S(100), true, S(2));
        Assert.Equal(0.9, clock.FractionAt(S(2)), 10);
        Assert.Equal(1, clock.FractionAt(S(14)));
        clock.Synchronize(S(0), S(100), true, S(15));
        Assert.Equal(0, clock.FractionAt(S(15)));
        clock.Synchronize(S(1), S(0), true, S(16));
        Assert.Equal(0, clock.FractionAt(S(18)));
    }

    [Fact]
    public void Hold_OnayGecikseBileNoktayiTiklandigiAndaDondurur()
    {
        var clock = new PlayheadClock();
        clock.Synchronize(S(10), S(100), true, S(0));
        clock.Hold(S(0.25));
        clock.Synchronize(S(11), S(100), true, S(1));
        Assert.Equal(0.1025, clock.FractionAt(S(1.2)), 10);
        clock.SetPlaying(false, S(1.25));
        Assert.Equal(0.1025, clock.FractionAt(S(10)), 10);
        clock.SetPlaying(true, S(10));
        Assert.False(clock.IsHeld);
        Assert.Equal(0.105, clock.FractionAt(S(10.25)), 10);
    }

    [Fact]
    public void Release_OnaysizKomuttaGercekSaateDoner()
    {
        var clock = new PlayheadClock();
        clock.Synchronize(S(10), S(100), true, S(0));
        clock.Hold(S(0));
        clock.Release();
        Assert.Equal(0.12, clock.FractionAt(S(2)), 10);
        clock.Hold(S(2));
        clock.Synchronize(S(30), S(100), true, S(3), jump: true);
        Assert.False(clock.IsHeld);
        Assert.Equal(0.30, clock.FractionAt(S(3)), 10);
    }
}
