using GearDock;
using Xunit;

namespace GearDock.Tests;

public sealed class VisibilityGuardTests
{
    [Fact]
    public void FirstHiddenCheckOnlyStartsTimer()
    {
        var guard = new VisibilityGuard();

        Assert.False(guard.ShouldRecreate(true, 100));
        Assert.False(guard.ShouldRecreate(true, 1099));
        Assert.True(guard.ShouldRecreate(true, 1100));
    }

    [Fact]
    public void VisibleStateAlwaysReturnsFalseAndResetsHiddenTimer()
    {
        var guard = new VisibilityGuard();

        Assert.False(guard.ShouldRecreate(true, 0));
        Assert.False(guard.ShouldRecreate(false, 900));
        Assert.False(guard.ShouldRecreate(true, 1000));
        Assert.False(guard.ShouldRecreate(true, 1999));
        Assert.True(guard.ShouldRecreate(true, 2000));
        Assert.False(guard.ShouldRecreate(false, 2001));
    }

    [Fact]
    public void ShortHiddenPeriodDoesNotTriggerRecreation()
    {
        var guard = new VisibilityGuard();

        Assert.False(guard.ShouldRecreate(true, 500));
        Assert.False(guard.ShouldRecreate(true, 1499));
    }

    [Fact]
    public void SustainedHiddenStateTriggersOnceThenWaitsForCooldown()
    {
        var guard = new VisibilityGuard();

        Assert.False(guard.ShouldRecreate(true, 0));
        Assert.True(guard.ShouldRecreate(true, 1000));
        Assert.False(guard.ShouldRecreate(true, 1001));
        Assert.False(guard.ShouldRecreate(true, 10999));
        Assert.True(guard.ShouldRecreate(true, 11000));
    }

    [Fact]
    public void HiddenAgainAfterVisibilityRecoveryStartsFreshTimer()
    {
        var guard = new VisibilityGuard();

        Assert.False(guard.ShouldRecreate(true, 0));
        Assert.False(guard.ShouldRecreate(true, 500));
        Assert.False(guard.ShouldRecreate(false, 600));
        Assert.False(guard.ShouldRecreate(true, 700));
        Assert.False(guard.ShouldRecreate(true, 1699));
        Assert.True(guard.ShouldRecreate(true, 1700));
    }

    [Fact]
    public void RecoveryDoesNotCancelRecreationCooldown()
    {
        var guard = new VisibilityGuard();

        Assert.False(guard.ShouldRecreate(true, 0));
        Assert.True(guard.ShouldRecreate(true, 1000));
        Assert.False(guard.ShouldRecreate(false, 2000));
        Assert.False(guard.ShouldRecreate(true, 2001));
        Assert.False(guard.ShouldRecreate(true, 2999));
        Assert.False(guard.ShouldRecreate(true, 10999));
        Assert.True(guard.ShouldRecreate(true, 11000));
    }
}
