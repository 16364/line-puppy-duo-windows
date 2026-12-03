using LinePuppyDuo.Core.Interaction;
using Xunit;

namespace LinePuppyDuo.Tests.Interaction;

/// <summary>
/// Tests for the pure overlay window geometry.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/test/java/com/linepuppy/app/overlay/OverlayGeometryTest.kt</c>;
/// every Kotlin test case has exactly one counterpart here.
/// </remarks>
public class OverlayGeometryTest
{
    [Fact]
    public void PetLeftOfCenter_SnapsLeft()
    {
        Assert.Equal(0, OverlayGeometry.SnapXToNearestEdge(10, 300, 1080));
    }

    [Fact]
    public void PetRightOfCenter_SnapsRight()
    {
        Assert.Equal(780, OverlayGeometry.SnapXToNearestEdge(700, 300, 1080));
    }

    [Fact]
    public void PetExactlyCentered_SnapsRight()
    {
        Assert.Equal(780, OverlayGeometry.SnapXToNearestEdge(390, 300, 1080));
    }

    [Fact]
    public void ScreenNarrowerThanPet_ReturnsZero()
    {
        Assert.Equal(0, OverlayGeometry.SnapXToNearestEdge(10, 500, 400));
    }

    [Fact]
    public void DragPosition_IsClampedInsideScreen()
    {
        Assert.Equal(0, OverlayGeometry.ClampXToScreen(-80, 300, 1080));
        Assert.Equal(780, OverlayGeometry.ClampXToScreen(1000, 300, 1080));
        Assert.Equal(500, OverlayGeometry.ClampXToScreen(500, 300, 1080));
    }
}
