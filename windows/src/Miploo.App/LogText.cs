using Miploo.Core;

namespace Miploo.App;

/// <summary>What a log line says about an error (review p5 I-1): its kind, never its message. A .NET file error's
/// message quotes the full path, which holds the Windows user name, and a library error's can hold pet names; the log
/// keeps neither (<see cref="AppLog"/>). The kind is the type and its HRESULT, a library error's kind, and the same for
/// the first causes.</summary>
public static class LogText
{
    /// <summary>Causes named after the error itself.</summary>
    private const int MaximumCauses = 2;

    public static string Failure(Exception? error)
    {
        if (error is null)
        {
            return "unknown error";
        }
        var text = Kind(error);
        var cause = error.InnerException;
        for (var named = 0; cause is not null && named < MaximumCauses; named++, cause = cause.InnerException)
        {
            text += ", from " + Kind(cause);
        }
        return text;
    }

    private static string Kind(Exception error) => error is PetLibraryException library
        ? $"{nameof(PetLibraryException)} {library.Error.Kind}"
        : FormattableString.Invariant($"{error.GetType().Name} 0x{error.HResult:X8}");
}
