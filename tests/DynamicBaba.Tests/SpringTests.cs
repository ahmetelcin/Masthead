using DynamicBaba.Core.Animation;

namespace DynamicBaba.Tests;

public class SpringTests
{
    private static Spring Create(double damping = 0.75) => new(0, 0.4, damping, 0.01) { Target = 100 };

    [Theory]
    [InlineData(0.75)]
    [InlineData(1)]
    public void Reaches_target_and_settles(double damping)
    {
        var s = Create(damping);
        for (int i = 0; i < 300; i++) s.Advance(1 / 144.0);
        Assert.True(s.IsSettled);
        Assert.Equal(100, s.Value);
    }

    [Theory]
    [InlineData(0.75)]
    [InlineData(1)]
    public void Does_not_depend_on_frame_rate(double damping)
    {
        var fast = Create(damping);
        var slow = Create(damping);
        for (int i = 0; i < 240; i++) fast.Advance(0.2 / 240);
        slow.Advance(0.2);
        Assert.Equal(slow.Value, fast.Value, 6);
        Assert.Equal(slow.Velocity, fast.Velocity, 5);
    }

    [Theory]
    [InlineData(0.75)]
    [InlineData(1)]
    public void Velocity_is_derivative_of_position(double damping)
    {
        var a = Create(damping);
        a.Advance(0.1);
        double before = a.Value, v = a.Velocity;
        a.Advance(1e-6);
        Assert.Equal(v, (a.Value - before) / 1e-6, 1);
    }

    [Fact]
    public void Interrupting_keeps_position_and_velocity()
    {
        var s = Create();
        s.Advance(0.1);
        double value = s.Value, velocity = s.Velocity;
        s.Target = 0;
        Assert.Equal(value, s.Value);
        Assert.Equal(velocity, s.Velocity);
        s.Advance(0.001);
        Assert.True(s.Value > value, "hız korunduğu için önce aynı yönde biraz daha ilerlemeli");
        Assert.InRange(s.Value - value, 0, velocity * 0.001);
    }

    [Fact]
    public void Does_not_settle_while_passing_through_target()
    {
        var s = Create(0.3);
        double max = 0;
        for (int i = 0; i < 200; i++) { s.Advance(0.002); max = Math.Max(max, s.Value); }
        Assert.True(max > 110);
    }
}
