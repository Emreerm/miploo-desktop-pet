namespace Miploo.App.Tests;

/// <summary>Errors whose message quotes a full path holding a Windows user name, as .NET file errors do. A log line
/// about one may name its kind (<see cref="LogText.Failure"/>), never its text.</summary>
internal static class LeakyErrors
{
    public const string UserName = "Ada.Lovelace";
    public const string FilePath = @"C:\Users\" + UserName + @"\AppData\Local\Miploo\pets\pet-0001\pet.json";

    public static IOException Io() =>
        new($"The process cannot access the file '{FilePath}' because it is being used by another process.");

    public static UnauthorizedAccessException Access() => new($"Access to the path '{FilePath}' is denied.");

    public static InvalidOperationException Bug() => new($"Unexpected state reading '{FilePath}'.");

    /// <summary>The line names <paramref name="kind"/> (a type name) with its HRESULT, and nothing of the message.</summary>
    public static void AssertKindOnly(string line, string kind)
    {
        Assert.Contains(kind + " 0x", line, StringComparison.Ordinal);
        Assert.DoesNotContain(UserName, line, StringComparison.Ordinal);
        Assert.DoesNotContain(@"C:\", line, StringComparison.Ordinal);
    }
}
