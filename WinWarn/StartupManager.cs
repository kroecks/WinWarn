using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WinWarn;

/// <summary>
/// Turns "Start with Windows" on and off through the current user's Run key
/// (HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run). No admin rights needed.
/// </summary>
public static class StartupManager
{
    private const string RunKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WinWarn";

    private static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;

    public static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(ValueName) is string;
    }

    public static void SetEnabled(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (enabled)
            key.SetValue(ValueName, $"\"{ExePath}\"");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// If startup is on but the exe has been moved since, point the entry at the current location.
    /// </summary>
    public static void RefreshPathIfEnabled()
    {
        try
        {
            if (IsEnabled())
                SetEnabled(true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not refresh startup entry: {ex.Message}");
        }
    }
}
