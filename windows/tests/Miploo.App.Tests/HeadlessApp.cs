using Avalonia;
using Avalonia.Headless;

namespace Miploo.App.Tests;

/// <summary>The app's own <see cref="App"/> (with its theme) on Avalonia's headless platform, drawing with Skia for
/// real (not the headless no-op renderer), so tests can render controls and read the pixels back. One session per
/// test run; every test that touches Avalonia runs its body on the session's UI thread through <see cref="Run"/>.</summary>
public static class HeadlessApp
{
    private static readonly Lazy<HeadlessUnitTestSession> Session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Called by the headless session (by name) to configure Avalonia.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    /// <summary>Runs <paramref name="body"/> on the headless UI thread and rethrows its failure here.</summary>
    public static void Run(Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        Session.Value.Dispatch(body, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
    }
}
