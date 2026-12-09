using System.Diagnostics;
using System.Runtime.Versioning;
using Avalonia;

namespace Miploo.App.Platform.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsPlatform : IPlatform
{
    public WindowsPlatform(WindowMode windowMode, AppLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        Windows = new WindowsWindowStyler(windowMode, log);
        Clipboard = new AvaloniaClipboardText(log.Write);
        var executable = Platform.StartWithWindows.ExecutableFor(Environment.ProcessPath, Path.GetTempPath());
        if (executable is null && !Package.IsPackaged)
        {
            log.Write(Platform.StartWithWindows.UnavailableLine(Environment.ProcessPath));
        }
        // Packaged: the package's startup task (the Run key does nothing there); otherwise the Run key.
        StartWithWindows = StartWithWindowsChoice.Create(Package, () => new WindowsRunKey(),
            () => new WindowsStartupTask(PackagedStartWithWindows.TaskId), executable, log.Write);
    }

    public IStartWithWindows StartWithWindows { get; }

    public IPackageInfo Package { get; } = WindowsPackageInfo.Read();

    public IClipboardText Clipboard { get; }

    /// <summary>The Recycle Bin (<c>SHFileOperationW</c>).</summary>
    public Miploo.Core.IRecycleBin RecycleBin(string dataRoot) => new WindowsRecycleBin();

    public IWindowStyler Windows { get; }
    public IPointer Pointer { get; } = new WindowsPointer();
    public IMonotonicClock Clock { get; } = new StopwatchClock();
    public IIdleTime IdleTime { get; } = new WindowsIdleTime();

    public bool SessionLocked => WindowsSessionLock.IsLocked;

    public IFullScreenWatch FullScreen { get; } = new WindowsFullScreenWatch();

    /// <summary>Named mutex first, exclusive lock file second; both are held until disposed.</summary>
    public ISingleInstance SingleInstance { get; } =
        new CompositeSingleInstance(new MutexSingleInstance(), new LockFileSingleInstance());

    /// <summary>The Windows display languages in the user's order (<c>GetUserPreferredUILanguages</c>); the
    /// process UI culture when the call fails.</summary>
    public IReadOnlyList<string> PreferredUiLanguages()
    {
        var languages = UiLanguages.Read();
        if (languages.Count > 0)
        {
            return languages;
        }
        var name = System.Globalization.CultureInfo.CurrentUICulture.Name;
        return name.Length == 0 ? [] : [name];
    }

    /// <summary>Avalonia's active composition mode is internal; what is public is the configured order
    /// (<see cref="Program.CompositionModes"/>) and whether ANGLE (the GPU path every composition mode needs) is
    /// loaded. The window's own style (logged by the styler) then shows composition vs redirection surface.</summary>
    public string DescribeGraphics()
    {
        var angle = false;
        try
        {
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule module in process.Modules)
            {
                if (string.Equals(module.ModuleName, "av_libglesv2.dll", StringComparison.OrdinalIgnoreCase))
                {
                    angle = true;
                    break;
                }
            }
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"windows={Environment.OSVersion.Version}; modules unreadable ({error.GetType().Name})";
        }
        return $"windows={Environment.OSVersion.Version}; arch={System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}; " +
            $"rendering order={string.Join(",", Program.RenderingModes)}; composition order={string.Join(",", Program.CompositionModes)}; " +
            $"angle loaded={(angle ? "yes (GPU)" : "no (software)")}";
    }
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsPointer : IPointer
{
    /// <summary>Physical pixels: the app is per-monitor-v2 DPI aware (app.manifest).</summary>
    /// <remarks><c>GetCursorPos</c> fails while the secure desktop (lock screen, UAC prompt) has the input: unknown,
    /// not (0,0).</remarks>
    public PixelPoint? Position =>
        NativeMethods.GetCursorPos(out var point) ? new PixelPoint(point.X, point.Y) : null;

    /// <summary>The high bit of <c>GetAsyncKeyState</c> is the button's current state. Physical buttons, so a
    /// swapped-button setting does not matter for "any".</summary>
    public bool AnyButtonDown =>
        IsDown(NativeMethods.VK_LBUTTON) || IsDown(NativeMethods.VK_RBUTTON) || IsDown(NativeMethods.VK_MBUTTON);

    private static bool IsDown(int virtualKey) => NativeMethods.GetAsyncKeyState(virtualKey) < 0;
}

[SupportedOSPlatform("windows")]
internal static class UiLanguages
{
    public static unsafe IReadOnlyList<string> Read()
    {
        uint length = 0;
        if (!NativeMethods.GetUserPreferredUILanguages(NativeMethods.MUI_LANGUAGE_NAME, out _, null, ref length) || length == 0)
        {
            return [];
        }
        var buffer = new char[length];
        fixed (char* start = buffer)
        {
            if (!NativeMethods.GetUserPreferredUILanguages(NativeMethods.MUI_LANGUAGE_NAME, out _, start, ref length))
            {
                return [];
            }
        }
        // A double-null-terminated list of names.
        return new string(buffer, 0, (int)Math.Min(length, (uint)buffer.Length))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
