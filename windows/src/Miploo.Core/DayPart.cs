namespace Miploo.Core;

/// <summary>Part of the local day: morning 06–11, day 11–18, evening 18–23, night 23–06.
/// Raw values (<c>morning</c>, <c>day</c>, <c>evening</c>, <c>night</c>) via <c>RawValue</c>.</summary>
public enum DayPart
{
    Morning,
    Day,
    Evening,
    Night,
}

public static class DayPartExtensions
{
    private static readonly DayPart[] AllCasesArray = [DayPart.Morning, DayPart.Day, DayPart.Evening, DayPart.Night];

    extension(DayPart)
    {
        /// <summary>Every part in declaration order (Swift <c>allCases</c>).</summary>
        public static IReadOnlyList<DayPart> AllCases => AllCasesArray;

        /// <summary>Swift <c>DayPart(hour:)</c>. <paramref name="hour"/> is a local hour 0...23; values
        /// outside wrap around the day. <c>long</c> mirrors the 64-bit Swift <c>Int</c>.</summary>
        public static DayPart FromHour(long hour) => Wrapped(hour) switch
        {
            >= 6 and < 11 => DayPart.Morning,
            >= 11 and < 18 => DayPart.Day,
            >= 18 and < 23 => DayPart.Evening,
            _ => DayPart.Night,
        };

        /// <summary>Lunch lines are said from 12:00 to 14:00.</summary>
        public static bool IsLunch(long hour) => Wrapped(hour) is >= 12 and < 14;
    }

    extension(DayPart part)
    {
        public string RawValue => part switch
        {
            DayPart.Morning => "morning",
            DayPart.Day => "day",
            DayPart.Evening => "evening",
            DayPart.Night => "night",
            _ => throw new ArgumentOutOfRangeException(nameof(part), part, "Unknown day part."),
        };
    }

    /// <summary><paramref name="hour"/> in 0...23; the remainder never overflows, even for <c>long.MinValue</c>.
    /// C# <c>%</c> takes the sign of the dividend, as Swift's does.</summary>
    private static long Wrapped(long hour) => (hour % 24 + 24) % 24;
}
