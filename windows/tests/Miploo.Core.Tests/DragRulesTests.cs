namespace Miploo.Core.Tests;

public class DragRulesTests
{
    [Fact]
    public void ThresholdIsThreePoints()
    {
        Assert.Equal(3, DragRules.DragThreshold);
    }

    [Fact]
    public void DragStartsOnlyOnceTheCursorMovedThreePoints()
    {
        Assert.False(DragRules.PassesThreshold(dx: 0, dy: 0));
        Assert.False(DragRules.PassesThreshold(dx: 2, dy: 2));
        Assert.True(DragRules.PassesThreshold(dx: 3, dy: 0));
        Assert.True(DragRules.PassesThreshold(dx: 0, dy: -3));
        Assert.True(DragRules.PassesThreshold(dx: -2.2, dy: 2.2));
    }

    [Fact]
    public void NonFiniteMovementDoesNotStartADrag()
    {
        Assert.False(DragRules.PassesThreshold(dx: double.NaN, dy: 0));
        Assert.False(DragRules.PassesThreshold(dx: double.PositiveInfinity, dy: 0));
    }

    [Fact]
    public void DropHeightIsTheFeetAboveTheFloor()
    {
        Assert.Equal(200, DragRules.DropHeight(feetY: 250, floorY: 50));
    }

    [Fact]
    public void DropHeightBelowOnePointIsZero()
    {
        Assert.Equal(1, DragRules.DropDeadZone);
        Assert.Equal(0, DragRules.DropHeight(feetY: 50.9, floorY: 50));
        Assert.Equal(1, DragRules.DropHeight(feetY: 51, floorY: 50));
        Assert.Equal(0, DragRules.DropHeight(feetY: 20, floorY: 50));
    }

    [Fact]
    public void NonFiniteDropHeightIsZero()
    {
        Assert.Equal(0, DragRules.DropHeight(feetY: double.NaN, floorY: 0));
        Assert.Equal(0, DragRules.DropHeight(feetY: double.PositiveInfinity, floorY: 0));
    }

    [Fact]
    public void DemoDropIsClampedToTheScreenHeight()
    {
        Assert.Equal(1080, DragRules.DemoDropHeight(5000, screenHeight: 1080));
        Assert.Equal(400, DragRules.DemoDropHeight(400, screenHeight: 1080));
    }
}
