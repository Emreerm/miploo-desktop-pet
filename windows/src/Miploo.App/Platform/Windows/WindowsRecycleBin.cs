using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Miploo.Core;

namespace Miploo.App.Platform.Windows;

/// <summary>Sends a removed pet's folder to the Recycle Bin, where the user can restore it (Swift
/// <c>FileManager.trashItem</c>; inventory 4.15), with <c>SHFileOperationW</c>. Never deletes for good: the request
/// asks Windows to warn before destroying a folder the Recycle Bin cannot take (on a drive without one, or one too
/// big), and answering No, like any failure, throws, so the core keeps the pet (<c>TrashFailed</c>). Runs on the
/// library's background thread.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRecycleBin : IRecycleBin
{
    /// <exception cref="ArgumentException">The path is not a full path to a folder (see
    /// <see cref="RecycleBinRequest.For"/>).</exception>
    /// <exception cref="IOException">The operation failed or was cancelled; the folder was not moved.</exception>
    public void MoveToRecycleBin(string folderPath)
    {
        var request = RecycleBinRequest.For(folderPath);
        var (result, aborted) = NativeMethods.FileOperation(request);
        if (!RecycleBinRequest.Succeeded(result, aborted))
        {
            throw RecycleBinRequest.Refused(folderPath, result, aborted);
        }
    }
}

/// <summary>The arguments of the <c>SHFileOperationW</c> call that recycles a folder, built without the system so they
/// can be tested anywhere.</summary>
public sealed record RecycleBinRequest(uint Function, string From, ushort Flags)
{
    /// <summary><c>FO_DELETE</c>: with <see cref="FOF_ALLOWUNDO"/>, to the Recycle Bin.</summary>
    public const uint FO_DELETE = 0x0003;

    /// <summary>No progress dialog.</summary>
    public const ushort FOF_SILENT = 0x0004;

    /// <summary>No "are you sure" question: the import window asked already.</summary>
    public const ushort FOF_NOCONFIRMATION = 0x0010;

    /// <summary>Into the Recycle Bin, so it can be restored.</summary>
    public const ushort FOF_ALLOWUNDO = 0x0040;

    /// <summary>No error dialog: a failure is reported by the import window.</summary>
    public const ushort FOF_NOERRORUI = 0x0400;

    /// <summary>Warn before a folder would be destroyed instead of recycled. Without it the flags above delete such a
    /// folder silently; this partly overrides <see cref="FOF_NOCONFIRMATION"/>.</summary>
    public const ushort FOF_WANTNUKEWARNING = 0x4000;

    public const ushort RecycleFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT | FOF_WANTNUKEWARNING;

    /// <summary>The error for a move that failed: the folder's name (the pet's id) and the operation's code, never the
    /// full path, which holds the Windows user name and may reach the log (review p5 I-1).</summary>
    public static IOException Refused(string folderPath, int result, bool aborted)
    {
        ArgumentNullException.ThrowIfNull(folderPath);
        // Both separators on every system (the tests run on macOS too).
        var trimmed = folderPath.TrimEnd('\\', '/');
        var name = trimmed[(trimmed.LastIndexOfAny(['\\', '/']) + 1)..];
        return new IOException(FormattableString.Invariant(
            $"The Recycle Bin did not take {name} (SHFileOperation 0x{result:X}{(aborted ? ", cancelled" : "")})."));
    }

    /// <summary>The request for <paramref name="folderPath"/>: its full path without a trailing separator, ended by two
    /// nulls (the list <c>pFrom</c> takes).</summary>
    /// <exception cref="ArgumentNullException"><paramref name="folderPath"/> is null.</exception>
    /// <exception cref="ArgumentException">It is empty, relative, holds a null character, or names a whole drive.</exception>
    public static RecycleBinRequest For(string folderPath)
    {
        ArgumentNullException.ThrowIfNull(folderPath);
        if (folderPath.Length == 0 || folderPath.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(folderPath))
        {
            throw new ArgumentException("A full path to a folder is needed.", nameof(folderPath));
        }
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? ""), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A whole drive is never sent to the Recycle Bin.", nameof(folderPath));
        }
        return new RecycleBinRequest(FO_DELETE, full + "\0\0", RecycleFlags);
    }

    /// <summary>The call returned 0 and nothing was cancelled (the user answering No to the warning).</summary>
    public static bool Succeeded(int result, bool aborted) => result == 0 && !aborted;
}

/// <summary><c>SHFileOperationW</c> (shell32), for <see cref="WindowsRecycleBin"/> only.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>Runs <paramref name="request"/>; the result code and whether anything was aborted.</summary>
    public static (int Result, bool Aborted) FileOperation(RecycleBinRequest request)
    {
        fixed (char* from = request.From)
        {
            // shellapi.h packs SHFILEOPSTRUCT to 1 byte on 32-bit Windows only.
            if (IntPtr.Size == 8)
            {
                var operation = new FileOperation64 { Function = request.Function, From = from, Flags = request.Flags };
                var result = SHFileOperationW(&operation);
                return (result, operation.AnyOperationsAborted != 0);
            }
            var packed = new FileOperation32 { Function = request.Function, From = from, Flags = request.Flags };
            var packedResult = SHFileOperationW(&packed);
            return (packedResult, packed.AnyOperationsAborted != 0);
        }
    }

    [LibraryImport(Shell32)]
    private static partial int SHFileOperationW(void* operation);

    /// <summary><c>SHFILEOPSTRUCTW</c>, natural alignment (64-bit).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FileOperation64
    {
        public nint Window;
        public uint Function;
        public char* From;
        public char* To;
        public ushort Flags;
        public int AnyOperationsAborted;
        public nint NameMappings;
        public char* ProgressTitle;
    }

    /// <summary><c>SHFILEOPSTRUCTW</c>, packed to 1 byte (32-bit).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct FileOperation32
    {
        public nint Window;
        public uint Function;
        public char* From;
        public char* To;
        public ushort Flags;
        public int AnyOperationsAborted;
        public nint NameMappings;
        public char* ProgressTitle;
    }
}
