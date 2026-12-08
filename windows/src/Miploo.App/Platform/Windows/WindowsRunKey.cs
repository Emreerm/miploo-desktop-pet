using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Miploo.App.Platform.Windows;

/// <summary>The current user's Run key in the registry (no administrator rights needed). Each call opens the key
/// and closes it again, so nothing is held between menu openings.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsRunKey : IRunKey
{
    internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string? Read(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }

    public void Write(string name, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void Delete(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
