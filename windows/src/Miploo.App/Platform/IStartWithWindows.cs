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
/// it: one string value. Refusals are <see cref="UnauthorizedAccessException"/>, <see cref="SecurityException"/>
/// or <see cref="IOException"/>.</summary>
public interface IRunKey
{
    /// <summary>The value's string; null when the value (or the key) does not exist.</summary>
    string? Read(string name);

    /// <summary>Creates or replaces the value (a plain string, <c>REG_SZ</c>).</summary>
    void Write(string name, string value);

    /// <summary>Removes the value; a missing value is not an error.</summary>
    void Delete(string name);
}

/// <summary>The start-with-Windows rule over a Run key: the value <see cref="ValueName"/> holds the quoted full path
/// of the running exe. <see cref="StartState.On"/> only when it names THIS copy (compared without case and surrounding
/// quotes): a value left by an older or moved copy, or a deleted zip folder, reads <see cref="StartState.Off"/> and is
/// replaced when the user turns it on. A refused read, write or delete makes it <see cref="StartState.Unavailable"/>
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
            return SamePath(stored, _executable) ? StartState.On : StartState.Off;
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

    private static bool IsRefusal(Exception error) =>
        error is UnauthorizedAccessException or SecurityException or IOException;

    private void Refused(string what, Exception error)
    {
        _refused = true;
        _warn?.Invoke($"start with Windows: {what} refused ({error.GetType().Name}: {error.Message}); unavailable this session");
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
