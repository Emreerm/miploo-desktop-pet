namespace Miploo.Core.Tests;

public class DayPartTests
{
    [Fact]
    public void EdgeHoursMapToTheRightPart()
    {
        var expected = new Dictionary<int, DayPart>
        {
            [5] = DayPart.Night, [6] = DayPart.Morning, [10] = DayPart.Morning, [11] = DayPart.Day,
            [17] = DayPart.Day, [18] = DayPart.Evening, [22] = DayPart.Evening, [23] = DayPart.Night,
            [0] = DayPart.Night,
        };
        foreach (var (hour, part) in expected)
        {
            Assert.True(part == DayPart.FromHour(hour), $"hour {hour}");
        }
    }

    [Fact]
    public void EveryHourHasExactlyTheSpecifiedPart()
    {
        for (var hour = 0; hour < 24; hour++)
        {
            var part = hour switch
            {
                >= 6 and < 11 => DayPart.Morning,
                >= 11 and < 18 => DayPart.Day,
                >= 18 and < 23 => DayPart.Evening,
                _ => DayPart.Night,
            };
            Assert.True(part == DayPart.FromHour(hour), $"hour {hour}");
        }
    }

    [Fact]
    public void OutOfRangeHoursWrap()
    {
        Assert.Equal(DayPart.Night, DayPart.FromHour(24));
        Assert.Equal(DayPart.Morning, DayPart.FromHour(30));
        Assert.Equal(DayPart.Night, DayPart.FromHour(-1));
        Assert.Equal(DayPart.Day, DayPart.FromHour(-12));
        Assert.Equal(DayPart.Evening, DayPart.FromHour(48 + 19));
        Assert.Equal(DayPart.FromHour(long.MinValue % 24 + 24), DayPart.FromHour(long.MinValue));
        Assert.Equal(DayPart.FromHour(long.MaxValue % 24), DayPart.FromHour(long.MaxValue));
    }

    [Fact]
    public void LunchIsTwelveAndThirteen()
    {
        for (var hour = 0; hour < 24; hour++)
        {
            Assert.True(DayPart.IsLunch(hour) == (hour == 12 || hour == 13), $"hour {hour}");
        }
        Assert.True(DayPart.IsLunch(36));
        Assert.True(DayPart.IsLunch(-11));
        Assert.False(DayPart.IsLunch(14));
    }

    // C#-only (task 2 review M1): Swift `DayPart: CaseIterable`, declaration order.
    [Fact]
    public void AllCasesAreInDeclarationOrder()
    {
        Assert.Equal([DayPart.Morning, DayPart.Day, DayPart.Evening, DayPart.Night], DayPart.AllCases);
    }
}
