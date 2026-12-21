using System.Drawing;
using GearDock;
using Xunit;

namespace GearDock.Tests;

public sealed class DesktopPlacementTests
{
    private static readonly Rectangle[] WorkAreas =
    {
        new Rectangle(0, 0, 1920, 1080),
        new Rectangle(-1600, -200, 1600, 900)
    };

    [Fact]
    public void FitWithoutSavedPlacementUsesTopRightOfPrimary()
    {
        var result = DesktopPlacement.Fit(null, 400, 300, WorkAreas);

        Assert.Equal(new DesktopPlacement(1496, 24, true), result);
    }

    [Fact]
    public void FitKeepsSavedPlacementOnNegativeCoordinateSecondary()
    {
        var saved = new DesktopPlacement(-1200, -100, false);

        var result = DesktopPlacement.Fit(saved, 400, 300, WorkAreas);

        Assert.Equal(saved, result);
        Assert.False(result.Locked);
    }

    [Fact]
    public void FitClampsPartiallyOutOfBoundsPlacementWithinItsWorkArea()
    {
        var saved = new DesktopPlacement(-50, 650, false);

        var result = DesktopPlacement.Fit(saved, 400, 300, WorkAreas);

        Assert.Equal(new DesktopPlacement(-400, 400, false), result);
    }

    [Fact]
    public void FitFallsBackWhenBelowTheSecondaryScreen()
    {
        var saved = new DesktopPlacement(-50, 750, false);
        Assert.Equal(new DesktopPlacement(1496, 24, false),
            DesktopPlacement.Fit(saved, 400, 300, WorkAreas));
    }

    [Fact]
    public void FitUsesWorkAreaContainingSavedTopLeft()
    {
        var saved = new DesktopPlacement(-1590, -190, true);

        var result = DesktopPlacement.Fit(saved, 200, 100, WorkAreas);

        Assert.Equal(saved, result);
    }

    [Fact]
    public void FitUsesPrimaryDefaultWhenSavedTopLeftIsOffScreenAndPreservesLock()
    {
        var saved = new DesktopPlacement(3000, 2000, false);

        var result = DesktopPlacement.Fit(saved, 400, 300, WorkAreas);

        Assert.Equal(new DesktopPlacement(1496, 24, false), result);
    }

    [Fact]
    public void FitPlacesOversizedWindowAtWorkAreaTopLeft()
    {
        var saved = new DesktopPlacement(-1500, 600, false);

        var result = DesktopPlacement.Fit(saved, 2000, 1200, WorkAreas);

        Assert.Equal(new DesktopPlacement(-1600, -200, false), result);
    }
}
