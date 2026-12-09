using System.Security;
using Miploo.App.Shell;

namespace Miploo.App.Platform;

/// <summary>The "Start with Windows" entry (the Mac's Launch at Login, Settings.swift:112-152).</summary>
public interface IStartWithWindows
{
    /// <summary>Read from the system on every call, so a change made elsewhere (Task Manager's Startup tab, a
    /// registry edit) shows the next time the menu is built.</summary>
    StartState State { get; }

    /// <summary>Turns the entry on or off. Never throws for a refusal: the entry then reads
    /// <see cref="StartState.Unavailable"/> for the rest of the session.</summary>
    void Set(bool on);
}

/// <summary>The current user's Run key (<c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>) as the app uses
/// it: one string value, plus the value of the same name under
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run</c> where Task Manager's
/// Startup tab and Settings &gt; Apps &gt; Startup record that the user disabled the entry. The app only reads that
/// value and deletes its own; it never writes one. Refusals are <see cref="UnauthorizedAccessException"/>,
/// <see cref="SecurityException"/> or <see cref="IOException"/>.</summary>
public interface IRunKey
{
    /// <summary>The value's string; null when the value (or the key) does not exist.</summary>
    string? Read(string name);

    /// <summary>Creates or replaces the value (a plain string, <c>REG_SZ</c>).</summary>
    void Write(string name, string value);

    /// <summary>Removes the value; a missing value is not an error.</summary>
    void Delete(string name);

    /// <summary>The approval value's bytes; null when it (or its key) does not exist, an empty array when it is not
    /// binary.</summary>
    byte[]? ReadApproval(string name);

    /// <summary>Removes the approval value (absence means enabled); a missing value is not an error.</summary>
    void DeleteApproval(string name);
}

/// <summary>The start-with-Windows rule over a Run key: the value <see cref="ValueName"/> holds the quoted full path
/// of the running exe. <see cref="StartState.On"/> only when it names THIS copy (compared without case and surrounding
/// quotes): a value left by an older or moved copy, or a deleted zip folder, reads <see cref="StartState.Off"/> and is
/// replaced when the user turns it on. An entry the user disabled in Task Manager (an odd first byte in its
/// approval value) reads <see cref="StartState.Off"/>; turning it on writes the Run value and deletes that approval
/// value, turning it off deletes the Run value only. An approval value that cannot be read, or holds no bytes, is
/// passed over: the state then comes from the Run value alone (one warning line). A refused read, write or delete makes it <see cref="StartState.Unavailable"/>
/// for the session (one warning line), as the Mac disables its item after a failed registration
/// (Settings.swift:121-151). Without an exe path it is unavailable and never touches the key.</summary>
public sealed class StartWithWindows : IStartWithWindows
{
    /// <summary>The value's name in the Run key: the product's display name.</summary>
    public const string ValueName = "Miploo";

    private readonly IRunKey _key;
    private readonly string? _executable;
    private readonly Action<string>? _warn;
    private bool _refused;
    private bool _approvalWarned;

    /// <param name="executablePath">The running exe (<c>Environment.ProcessPath</c>); null when unknown.</param>
    public StartWithWindows(IRunKey key, string? executablePath, Action<string>? warn = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        _key = key;
        _executable = string.IsNullOrWhiteSpace(executablePath) ? null : executablePath;
        _warn = warn;
    }

    public StartState State
    {
        get
        {
            if (_refused || _executable is null)
            {
                return StartState.Unavailable;
            }
            string? stored;
            try
            {
                stored = _key.Read(ValueName);
            }
            catch (Exception error) when (IsRefusal(error))
            {
                Refused("read", error);
                return StartState.Unavailable;
            }
            if (!SamePath(stored, _executable))
            {
                return StartState.Off;
            }
            return DisabledByUser(ReadApproval()) ? StartState.Off : StartState.On;
        }
    }

    private byte[]? ReadApproval()
    {
        try
        {
            return _key.ReadApproval(ValueName);
        }
        catch (Exception error) when (IsRefusal(error))
        {
            if (!_approvalWarned)
            {
                _approvalWarned = true;
                _warn?.Invoke($"start with Windows: Task Manager's approval could not be read ({LogText.Failure(error)}); the Run value alone decides");
            }
            return null;
        }
    }

    public void Set(bool on)
    {
        if (_refused || _executable is null)
        {
            return;
        }
        try
        {
            if (on)
            {
                _key.Write(ValueName, $"\"{_executable}\"");
                _key.DeleteApproval(ValueName);
            }
            else
            {
                _key.Delete(ValueName);
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refused(on ? "write" : "delete", error);
        }
    }

    /// <summary>Whether a stored value names <paramref name="executable"/>: surrounding white space and one pair of
    /// surrounding double quotes are ignored, letter case is ignored (Windows paths); anything else, arguments
    /// included, makes it another value.</summary>
    public static bool SamePath(string? stored, string executable)
    {
        ArgumentNullException.ThrowIfNull(executable);
        if (stored is null)
        {
            return false;
        }
        var value = stored.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            value = value[1..^1];
        }
        return value.Length > 0 && string.Equals(value, executable, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether an approval value marks the entry disabled. Windows writes 12 bytes, the first <c>02</c>
    /// (or <c>06</c>) when enabled and <c>03</c> (or <c>07</c>) when disabled, followed by the time it was
    /// disabled; this format is described by third parties, not by Microsoft, so only the low bit of the first byte
    /// is trusted. No value, or no bytes, means enabled.</summary>
    public static bool DisabledByUser(byte[]? approval) => approval is { Length: > 0 } && (approval[0] & 1) == 1;

    /// <summary>The executable a Run value may name, or null when none should: no path, the <c>dotnet</c> host (a
    /// development launch, where the Run value would start a bare <c>dotnet</c>), or a copy under the temp folder
    /// (an exe opened straight from a zip, which Windows deletes later).</summary>
    public static string? ExecutableFor(string? processPath, string tempPath)
    {
        ArgumentNullException.ThrowIfNull(tempPath);
        if (string.IsNullOrWhiteSpace(processPath))
        {
            return null;
        }
        var name = processPath[(processPath.LastIndexOfAny(['\\', '/']) + 1)..];
        if (name.Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            || name.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        var temp = tempPath.TrimEnd('\\', '/');
        if (temp.Length > 0
            && processPath.Length > temp.Length
            && processPath.StartsWith(temp, StringComparison.OrdinalIgnoreCase)
            && processPath[temp.Length] is '\\' or '/')
        {
            return null;
        }
        return processPath;
    }

    /// <summary>The log line for a copy that may not write a Run value (<see cref="ExecutableFor"/> gave null). It
    /// names the exe only: its folder holds the Windows user name.</summary>
    public static string UnavailableLine(string? processPath)
    {
        var name = string.IsNullOrWhiteSpace(processPath)
            ? "an unknown executable"
            : processPath[(processPath.LastIndexOfAny(['\\', '/']) + 1)..];
        return $"start with Windows: unavailable for {name} (the dotnet host, or a copy under the temp folder such as an opened zip)";
    }

    private static bool IsRefusal(Exception error) =>
        error is UnauthorizedAccessException or SecurityException or IOException;

    private void Refused(string what, Exception error)
    {
        _refused = true;
        _warn?.Invoke($"start with Windows: {what} refused ({LogText.Failure(error)}); unavailable this session");
    }
}

/// <summary>Systems without a Run key (the macOS development build): always unavailable.</summary>
public sealed class NoStartWithWindows : IStartWithWindows
{
    public static NoStartWithWindows Instance { get; } = new();

    private NoStartWithWindows()
    {
    }

    public StartState State => StartState.Unavailable;

    public void Set(bool on)
    {
    }
}
