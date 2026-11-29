using Koy.Core.Power;
using Koy.Core.Settings;

namespace Koy.Core.Tests.Power;

public class KeepAwakeTests
{
    private sealed class FakeSetter : IExecutionStateSetter
    {
        public List<bool> Calls { get; } = [];
        public bool Disposed { get; private set; }
        public void Apply(bool required) => Calls.Add(required);
        public void Dispose() => Disposed = true;
    }

    [Theory]
    [InlineData(false, false, false, KeepAwakeReason.None)]
    [InlineData(false, false, true, KeepAwakeReason.None)]
    [InlineData(false, true, false, KeepAwakeReason.None)]
    [InlineData(false, true, true, KeepAwakeReason.Focus)]
    [InlineData(true, false, false, KeepAwakeReason.Manual)]
    [InlineData(true, false, true, KeepAwakeReason.Manual)]
    [InlineData(true, true, false, KeepAwakeReason.Manual)]
    [InlineData(true, true, true, KeepAwakeReason.Manual)]
    public void Policy_combines_manual_option_and_focus(bool manual, bool auto, bool focus, KeepAwakeReason expected) =>
        Assert.Equal(expected, KeepAwakePolicy.Decide(manual, auto, focus));

    [Fact]
    public void Setting_defaults_to_off() => Assert.False(new AppSettings().Focus.KeepAwakeDuringFocus);

    [Fact]
    public void Toggle_on_and_off_applies_and_releases_once_each()
    {
        var setter = new FakeSetter();
        using var controller = new KeepAwakeController(setter);

        controller.ToggleManual();
        Assert.True(controller.IsActive);
        Assert.Equal(KeepAwakeReason.Manual, controller.Reason);

        controller.ToggleManual();
        Assert.False(controller.IsActive);
        Assert.Equal([true, false], setter.Calls);
    }

    [Fact]
    public void Repeated_inputs_do_not_reapply_the_same_state()
    {
        var setter = new FakeSetter();
        using var controller = new KeepAwakeController(setter, autoDuringFocus: true);

        controller.SetManual(true);
        controller.SetFocusRunning(true);
        controller.SetManual(true);

        Assert.Equal([true], setter.Calls);
    }

    [Fact]
    public void Focus_session_keeps_awake_only_when_the_option_is_on()
    {
        var off = new FakeSetter();
        using (var controller = new KeepAwakeController(off, autoDuringFocus: false))
        {
            controller.SetFocusRunning(true);
            Assert.False(controller.IsActive);
        }

        var on = new FakeSetter();
        using (var controller = new KeepAwakeController(on, autoDuringFocus: true))
        {
            controller.SetFocusRunning(true);
            Assert.Equal(KeepAwakeReason.Focus, controller.Reason);
            controller.SetFocusRunning(false);
            Assert.False(controller.IsActive);
        }

        Assert.DoesNotContain(true, off.Calls);
        Assert.Equal([true, false], on.Calls.Take(2));
    }

    [Fact]
    public void Manual_on_survives_the_end_of_a_focus_session()
    {
        var setter = new FakeSetter();
        using var controller = new KeepAwakeController(setter, autoDuringFocus: true);
        controller.SetFocusRunning(true);
        controller.SetManual(true);

        controller.SetFocusRunning(false);

        Assert.True(controller.IsActive);
        Assert.Equal(KeepAwakeReason.Manual, controller.Reason);
        Assert.Equal([true], setter.Calls);
    }

    [Fact]
    public void Turning_the_option_off_during_a_focus_session_releases()
    {
        var setter = new FakeSetter();
        using var controller = new KeepAwakeController(setter, autoDuringFocus: true);
        controller.SetFocusRunning(true);

        controller.SetAutoDuringFocus(false);

        Assert.False(controller.IsActive);
        Assert.Equal([true, false], setter.Calls);
    }

    [Fact]
    public void Changed_fires_on_each_input_change_including_reason_swaps()
    {
        using var controller = new KeepAwakeController(new FakeSetter(), autoDuringFocus: true);
        var count = 0;
        controller.Changed += (_, _) => count++;

        controller.SetFocusRunning(true);
        controller.SetManual(true);
        controller.SetManual(false);

        Assert.Equal(3, count);
    }

    [Fact]
    public void Dispose_releases_and_ignores_later_input()
    {
        var setter = new FakeSetter();
        var controller = new KeepAwakeController(setter);
        controller.SetManual(true);

        controller.Dispose();
        controller.SetManual(true);
        controller.Dispose();

        Assert.Equal([true, false], setter.Calls);
        Assert.True(setter.Disposed);
        Assert.False(controller.ManualOn);
    }

    [Fact]
    public void Dispose_without_ever_activating_still_releases_safely()
    {
        var setter = new FakeSetter();
        new KeepAwakeController(setter).Dispose();

        Assert.Equal([false], setter.Calls);
    }
}
