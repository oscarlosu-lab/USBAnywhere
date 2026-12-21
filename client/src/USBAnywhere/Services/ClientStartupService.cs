using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace USBAnywhere.Services;

/// <summary>
/// Manages per-user Windows logon startup registration for the USBAnywhere client.
/// </summary>
public static class ClientStartupService
{
    public const string AppName = "USBAnywhere";
    private const string RunRegistryKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    public static string BuildStartupCommand(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            throw new ArgumentException("Executable path must not be empty.", nameof(executablePath));

        return $"\"{executablePath.Trim().Trim('\"')}\" --minimized";
    }

    public static bool IsRegistered()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: false);
            return key?.GetValue(AppName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static bool Register(string? executablePath = null)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            var exePath = executablePath ?? Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(exePath))
                return false;

            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: true);
            if (key == null)
                return false;

            key.SetValue(AppName, BuildStartupCommand(exePath));
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool Unregister()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: true);
            key?.DeleteValue(AppName, throwOnMissingValue: false);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
