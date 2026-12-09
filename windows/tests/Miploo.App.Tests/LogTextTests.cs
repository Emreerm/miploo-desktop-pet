using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>Review p5 I-1: a log line says what kind of failure happened, never the error's message, which for a file
/// error quotes the full path (and so the Windows user name). The log keeps no path other than the data root
/// (<see cref="AppLog"/>).</summary>
public sealed class LogTextTests
{
    private const string UserPath = @"C:\Users\ayse\AppData\Roaming\Miploo\pets\pet-abc";

    [Fact]
    public void AFileErrorIsItsTypeAndCodeWithoutItsPath()
    {
        var error = new IOException($"The process cannot access the file '{UserPath}'.", unchecked((int)0x80070020));

        var text = LogText.Failure(error);

        Assert.Equal("IOException 0x80070020", text);
    }

    [Fact]
    public void ALibraryErrorIsItsKindAndItsCauseWithoutPetNames()
    {
        var trash = new PetLibraryException(PetLibraryError.TrashFailed,
            new UnauthorizedAccessException($"Access to the path '{UserPath}' is denied."));
        var ambiguous = new PetLibraryException(PetLibraryError.AmbiguousName(["Pamuk", "Boncuk"]));

        Assert.Equal($"PetLibraryException TrashFailed, from UnauthorizedAccessException 0x{trash.InnerException!.HResult:X8}",
            LogText.Failure(trash));
        Assert.Equal("PetLibraryException AmbiguousName", LogText.Failure(ambiguous));
    }

    [Fact]
    public void OnlyTheFirstCausesAreNamed()
    {
        Exception error = new IOException("innermost " + UserPath);
        for (var depth = 0; depth < 5; depth++)
        {
            error = new InvalidOperationException("wrap " + UserPath, error);
        }

        var text = LogText.Failure(error);

        Assert.DoesNotContain(UserPath, text, StringComparison.Ordinal);
        Assert.Equal(3, text.Split(", from ").Length);
    }

    /// <summary>Part 6 task 1: a Win32 error's HRESULT is always E_FAIL; its system error code is what tells kinds
    /// apart (5 access denied, 1400 invalid window), so it is named too. The message is still not.</summary>
    [Fact]
    public void AWin32ErrorNamesItsSystemCode()
    {
        var error = new System.ComponentModel.Win32Exception(1400, "Invalid window handle for " + UserPath);

        Assert.Equal("Win32Exception 0x80004005 code 1400", LogText.Failure(error));
    }

    [Fact]
    public void NoErrorIsUnknown()
    {
        Assert.Equal("unknown error", LogText.Failure(null));
    }

    [Fact]
    public void TheCodeIsAlwaysEightDigits()
    {
        Assert.Equal("SmallCodeException 0x00000005", LogText.Failure(new SmallCodeException()));
    }

    private sealed class SmallCodeException : Exception
    {
        public SmallCodeException()
            : base(UserPath)
        {
            HResult = 5;
        }
    }
}
