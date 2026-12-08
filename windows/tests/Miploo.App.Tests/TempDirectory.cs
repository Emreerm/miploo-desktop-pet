namespace Miploo.App.Tests;

/// <summary>A unique path under the system temp folder (<c>Path.GetTempPath()</c> + a GUID), removed on dispose.
/// The folder itself is not created: tests decide what goes there.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory(string prefix)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{prefix}-{Guid.NewGuid():N}");
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover temp folder must not fail the test that used it.
        }
    }
}
