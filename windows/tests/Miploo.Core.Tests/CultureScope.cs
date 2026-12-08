using System.Globalization;

namespace Miploo.Core.Tests;

/// <summary>Sets the current thread's culture and UI culture for one test and puts them back on dispose. Tests that
/// use it run in <see cref="ProcessLanguageCollection"/>, so no other test class runs next to them.</summary>
internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

    public CultureScope(string name)
    {
        CultureInfo.CurrentCulture = new CultureInfo(name);
        CultureInfo.CurrentUICulture = new CultureInfo(name);
    }

    /// <summary>The process cultures every culture-sensitive rule is run under: Turkish (dotted/dotless i) and English.</summary>
    public static TheoryData<string> ProcessCultures => new() { "tr-TR", "en-US" };

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }
}
