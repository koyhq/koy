using Koy.Core.Media;

namespace Koy.Core.Tests.Media;

public class PlaybackButtonStateTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Toggle_AnindaDegisirVeGercekDurumaDevreder(bool playing)
    {
        var state = new PlaybackButtonState();
        state.Toggle(playing);
        Assert.Equal(!playing, state.DisplayPlaying(playing));
        Assert.True(state.Confirm(!playing));
        Assert.Equal(!playing, state.DisplayPlaying(!playing));
        Assert.Equal(playing, state.DisplayPlaying(playing));
    }

    [Fact]
    public void Toggle_GecikenIlkOnayVeHataIkinciTiklamayiBozmaz()
    {
        var state = new PlaybackButtonState();
        var first = state.Toggle(true);
        state.Toggle(true);
        Assert.True(state.DisplayPlaying(true));
        Assert.False(state.Confirm(false));
        Assert.False(state.Reset(first));
        Assert.True(state.DisplayPlaying(false));
        Assert.True(state.Confirm(true));
    }

    [Fact]
    public void Reset_ZamanAsimiVeParcaDegisimindeGercekDurumaDoner()
    {
        var state = new PlaybackButtonState();
        state.Toggle(true);
        Assert.True(state.Reset());
        Assert.True(state.DisplayPlaying(true));
        var resume = state.Toggle(false);
        Assert.True(state.Reset(resume));
        Assert.False(state.DisplayPlaying(false));
    }
}
