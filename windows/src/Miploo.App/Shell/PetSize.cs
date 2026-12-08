namespace Miploo.App.Shell;

/// <summary>The "Pet Size" setting: the walk content height on screen in points (Mac <c>petSize</c>:
/// <c>small</c>/<c>medium</c>/<c>large</c> = 64/96/128 pt).</summary>
public enum PetSize
{
    Small = 64,
    Medium = 96,
    Large = 128,
}

public static class PetSizeExtensions
{
    extension(PetSize)
    {
        /// <summary>Exact, case-sensitive match of the stored value (<c>small</c>, <c>medium</c>, <c>large</c>).</summary>
        public static bool TryParse(string? rawValue, out PetSize size)
        {
            switch (rawValue)
            {
                case "small": size = PetSize.Small; return true;
                case "medium": size = PetSize.Medium; return true;
                case "large": size = PetSize.Large; return true;
                default: size = default; return false;
            }
        }
    }

    extension(PetSize size)
    {
        /// <summary>Swift <c>walkHeightPoints</c>: the walk content height on screen, in points (DIPs).</summary>
        public double WalkHeightPoints => size switch
        {
            PetSize.Small or PetSize.Medium or PetSize.Large => (int)size,
            _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Unknown pet size."),
        };

        public string RawValue => size switch
        {
            PetSize.Small => "small",
            PetSize.Medium => "medium",
            PetSize.Large => "large",
            _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Unknown pet size."),
        };
    }
}
