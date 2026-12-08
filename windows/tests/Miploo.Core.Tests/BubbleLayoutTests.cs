namespace Miploo.Core.Tests;

/// <summary>Port of BubbleLayoutTests.swift. Mac convention: origin bottom-left, y up.</summary>
public class BubbleLayoutTests
{
    private static readonly RectD Screen = new(0, 0, 1440, 900);
    private static readonly SizeD Size = new(120, 40);
    private const double TailWidth = 8;
    private const double Inset = 6;
    private const double Gap = 2;

    private static BubbleLayout.Placement Place(RectD pet, SizeD? size = null, RectD? screen = null) =>
        BubbleLayout.Place(pet, size ?? Size, TailWidth, Inset, Gap, screen ?? Screen);

    /// <summary>Bubble fully inside the screen, tail inside the caps.</summary>
    private static void AssertOnScreen(BubbleLayout.Placement placement, SizeD? size = null, RectD? screen = null)
    {
        var bubble = size ?? Size;
        var area = screen ?? Screen;
        var frame = new RectD(placement.Origin.X, placement.Origin.Y, bubble.Width, bubble.Height);
        Assert.True(area.Contains(frame), $"{frame} not in {area}");
        Assert.True(placement.TailX >= Inset);
        Assert.True(placement.TailX <= bubble.Width - Inset - TailWidth);
    }

    /// <summary>The tail's screen span lies over the pet.</summary>
    private static void AssertTailOverPet(BubbleLayout.Placement placement, RectD pet)
    {
        var tailMinX = placement.Origin.X + placement.TailX;
        Assert.True(tailMinX >= pet.MinX);
        Assert.True(tailMinX + TailWidth <= pet.MaxX);
    }

    [Fact]
    public void CentersTheTailOverThePetAboveItsTop()
    {
        var pet = new RectD(600, 0, 64, 64);
        var placement = Place(pet);
        Assert.Equal(new BubbleLayout.Placement(new PointD(572, 66), 56), placement);
        Assert.Equal(pet.MidX, placement.Origin.X + placement.TailX + TailWidth / 2);
        AssertOnScreen(placement);
    }

    [Fact]
    public void LeftEdgeSlidesTheBubbleInAndKeepsTheTailOverThePet()
    {
        var pet = new RectD(0, 0, 64, 64);
        var placement = Place(pet);
        Assert.Equal(0, placement.Origin.X);
        Assert.Equal(28, placement.TailX);
        AssertOnScreen(placement);
        AssertTailOverPet(placement, pet);
    }

    [Fact]
    public void PetPartlyOffTheLeftEdgeClampsTheTailToTheCap()
    {
        var pet = new RectD(-50, 0, 64, 64);
        var placement = Place(pet);
        Assert.Equal(0, placement.Origin.X);
        Assert.Equal(Inset, placement.TailX);
        AssertOnScreen(placement);
        AssertTailOverPet(placement, pet);
    }

    [Fact]
    public void RightEdgeSlidesTheBubbleInAndKeepsTheTailOverThePet()
    {
        var pet = new RectD(1376, 0, 64, 64);
        var placement = Place(pet);
        Assert.Equal(1320, placement.Origin.X);
        Assert.Equal(84, placement.TailX);
        AssertOnScreen(placement);
        AssertTailOverPet(placement, pet);
    }

    [Fact]
    public void PetWiderThanTheBubble()
    {
        var pet = new RectD(500, 0, 300, 100);
        var placement = Place(pet);
        Assert.Equal(new BubbleLayout.Placement(new PointD(590, 102), 56), placement);
        AssertOnScreen(placement);
        AssertTailOverPet(placement, pet);
    }

    [Fact]
    public void PetNearTheTopLowersTheBubble()
    {
        var pet = new RectD(600, 850, 64, 40);
        var placement = Place(pet);
        Assert.Equal(860, placement.Origin.Y);
        AssertOnScreen(placement);
        AssertTailOverPet(placement, pet);
    }

    [Fact]
    public void BubbleWiderThanTheScreenAlignsToItsLeft()
    {
        var narrow = new RectD(200, 0, 100, 900);
        var pet = new RectD(220, 0, 64, 64);
        var placement = Place(pet, screen: narrow);
        Assert.Equal(200, placement.Origin.X);
        Assert.True(placement.TailX >= Inset);
        Assert.True(placement.TailX <= Size.Width - Inset - TailWidth);
    }

    [Fact]
    public void SecondScreenWithOffsetOrigin()
    {
        var second = new RectD(1440, -200, 1920, 1080);
        var pet = new RectD(3300, -200, 64, 64);
        var placement = Place(pet, screen: second);
        AssertOnScreen(placement, screen: second);
        AssertTailOverPet(placement, pet);
        Assert.Equal(-134, placement.Origin.Y);
    }

    [Fact]
    public void PlacementIsOnWholePoints()
    {
        var pet = new RectD(600.3, 10.6, 63.5, 64.2);
        var placement = Place(pet);
        Assert.Equal(Math.Round(placement.Origin.X, MidpointRounding.AwayFromZero), placement.Origin.X);
        Assert.Equal(Math.Round(placement.Origin.Y, MidpointRounding.AwayFromZero), placement.Origin.Y);
        Assert.Equal(Math.Round(placement.TailX, MidpointRounding.AwayFromZero), placement.TailX);
        AssertOnScreen(placement);
    }

    // MARK: - Head

    [Fact]
    public void HeadIsTheHalfOfThePetItFaces()
    {
        var pet = new RectD(100, 50, 80, 60);
        Assert.Equal(new RectD(140, 50, 40, 60), BubbleLayout.HeadArea(pet, Facing.Right));
        Assert.Equal(new RectD(100, 50, 40, 60), BubbleLayout.HeadArea(pet, Facing.Left));
    }

    [Fact]
    public void TailPointsAtTheHeadOfAPetFacingRight()
    {
        var pet = new RectD(600, 0, 80, 60);
        var placement = Place(BubbleLayout.HeadArea(pet, Facing.Right));
        var tailCenter = placement.Origin.X + placement.TailX + TailWidth / 2;
        Assert.Equal(660, tailCenter, 1.0);
    }

    [Fact]
    public void EmptyPetRectIsItsOwnHead()
    {
        Assert.Equal(RectD.Zero, BubbleLayout.HeadArea(RectD.Zero, Facing.Right));
    }

    // C#-only: Swift rounded() is round-half-away-from-zero; Math.Round's default (to even) would put a bubble whose
    // centre lands on .5 one point off (here 72.5 -> 73 and -0.5 -> -1, not 72 and 0).
    [Fact]
    public void HalfPointsRoundAwayFromZero()
    {
        var wide = new RectD(-10000, -10000, 20000, 20000);
        var pet = new RectD(132.5, -2.5, 0, 0); // midX - 60 = 72.5; maxY + 2 = -0.5
        var placement = Place(pet, screen: wide);
        Assert.Equal(73, placement.Origin.X);
        Assert.Equal(-1, placement.Origin.Y);
    }
}
