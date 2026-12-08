namespace Miploo.Core;

/// <summary>Whether a launching Miploo must quit because another copy already runs. Two copies would draw every
/// pet twice, and an older copy left running after an update writes where the new one no longer reads.
///
/// The rule (ported unchanged from the Mac app): a process with a bundle identifier checks for other running
/// copies with the same identifier; if one that has not terminated exists, the new process quits. A binary without
/// a bundle identifier never checks. A launch with a temporary home (<see cref="TemporaryHomeVariable"/> set, as
/// for verification) skips the check. <see cref="ForceCheckVariable"/> overrides both home cases: <c>1</c> checks,
/// any other value does not. The Windows mechanism for finding other copies is decided by the app.</summary>
/// <remarks>This rule is about the user seeing pets twice, not about storage, and its bypasses are Mac habits:
/// <see cref="TemporaryHomeVariable"/> does not move <c>%LOCALAPPDATA%</c> on Windows, so a launch that sets it would
/// run a second copy on the user's real library. The Windows app therefore does not use this rule to protect the
/// pet library. Storage safety needs exactly one process per library root (see the <see cref="PetLibrary"/>
/// remarks): the app takes a named mutex keyed by the normalised library root before its first library call,
/// unconditionally, whatever this rule and the environment say. A second copy for verification uses a different
/// root, which gives it a different mutex.</remarks>
public static class SingleInstanceRule
{
    public const string TemporaryHomeVariable = "CFFIXED_USER_HOME";
    public const string ForceCheckVariable = "SCREENPET_SINGLE_INSTANCE";

    /// <remarks>Lookups in <paramref name="environment"/> use the dictionary's own comparer. Windows environment
    /// variable names are case-insensitive, so the Windows caller must build the dictionary with
    /// <see cref="StringComparer.OrdinalIgnoreCase"/> (for example from
    /// <see cref="Environment.GetEnvironmentVariables()"/>); on macOS the names are case-sensitive, as in Swift.</remarks>
    public static bool ChecksForOtherCopies(string? bundleIdentifier, IReadOnlyDictionary<string, string> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (string.IsNullOrEmpty(bundleIdentifier))
        {
            return false;
        }
        if (environment.TryGetValue(ForceCheckVariable, out var forced))
        {
            return forced == "1";
        }
        return !environment.ContainsKey(TemporaryHomeVariable);
    }

    /// <summary><paramref name="running"/> lists every running copy: process id and whether it terminated.</summary>
    public static bool AnotherCopyIsRunning(int ownPid, IEnumerable<(int Pid, bool IsTerminated)> running)
    {
        ArgumentNullException.ThrowIfNull(running);
        return running.Any(copy => copy.Pid != ownPid && !copy.IsTerminated);
    }
}
