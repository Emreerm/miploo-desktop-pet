namespace Miploo.App.Platform;

/// <summary>Whether the app runs from its MSIX package (the Microsoft Store copy) or as a plain exe (the zip).
/// Read once at start; a process never changes between the two.</summary>
public interface IPackageInfo
{
    bool IsPackaged { get; }

    /// <summary>The package family name (<c>&lt;name&gt;_&lt;publisher hash&gt;</c>) when packaged; null
    /// otherwise.</summary>
    string? FamilyName { get; }
}

/// <summary>Not packaged: every system but Windows, and Windows whenever the package cannot be read.</summary>
public sealed class NotPackaged : IPackageInfo
{
    public static NotPackaged Instance { get; } = new();

    private NotPackaged()
    {
    }

    public bool IsPackaged => false;
    public string? FamilyName => null;
}

/// <summary>The package as <c>GetCurrentPackageFamilyName</c> answers it, with the call passed in so the rule is
/// tested on every system (the Windows call is in <c>Windows.WindowsPackageInfo</c>). Anything but a clean answer
/// with a name reads as not packaged: the app then behaves as the zip copy, which works in a package too, only
/// with the Run key instead of the startup task.</summary>
public sealed class PackageInfo : IPackageInfo
{
    /// <summary><c>APPMODEL_ERROR_NO_PACKAGE</c>: the process has no package identity.</summary>
    public const int NoPackage = 15700;

    /// <summary><c>ERROR_INSUFFICIENT_BUFFER</c>: the length now holds what is needed.</summary>
    public const int InsufficientBuffer = 122;

    /// <summary>Far above any family name (Windows caps them at 64 + 1 + 13 characters); a larger answer is not
    /// trusted.</summary>
    private const uint MaximumLength = 1024;

    /// <summary><c>GetCurrentPackageFamilyName(ref length, buffer)</c>: a Win32 error code, 0 for success. The
    /// length is in characters with the terminating null, both ways; a null buffer asks for the length.</summary>
    public delegate int FamilyNameCall(ref uint length, char[]? buffer);

    private PackageInfo(string familyName)
    {
        FamilyName = familyName;
    }

    public bool IsPackaged => true;
    public string? FamilyName { get; }

    /// <summary>Asks for the length, then for the name. Never throws.</summary>
    public static IPackageInfo Read(FamilyNameCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        try
        {
            uint length = 0;
            if (call(ref length, null) != InsufficientBuffer || length is 0 or > MaximumLength)
            {
                return NotPackaged.Instance;
            }
            var buffer = new char[length];
            if (call(ref length, buffer) != 0)
            {
                return NotPackaged.Instance;
            }
            var name = new string(buffer, 0, (int)Math.Min(length, (uint)buffer.Length)).TrimEnd('\0');
            return name.Length == 0 ? NotPackaged.Instance : new PackageInfo(name);
        }
#pragma warning disable CA1031 // Any failure of the system call means "not packaged"; the app goes on as the zip copy.
        catch (Exception)
#pragma warning restore CA1031
        {
            return NotPackaged.Instance;
        }
    }
}
