using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace USBAnywhere.Services;

/// <summary>
/// Detects other USB sharing programs running on this PC that can claim the same devices.
/// It only reports them: nothing is stopped, changed or blocked.
/// </summary>
public static class UsbConflictDetector
{
    private static readonly (string Prefix, string Name)[] KnownPrograms =
    {
        ("vhusbd", "VirtualHere USB Server"),
        ("usbnetworkgate", "USB Network Gate"),
        ("usbredirector", "USB Redirector"),
        ("flexihub", "FlexiHub"),
    };

    /// <summary>Product names of the known programs found among the given process names, without duplicates.</summary>
    public static IReadOnlyList<string> Match(IEnumerable<string?> processNames)
    {
        var running = processNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => new string(n!.Where(char.IsLetterOrDigit).ToArray()))
            .ToList();

        return KnownPrograms
            .Where(p => running.Any(n => n.StartsWith(p.Prefix, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.Name)
            .ToList();
    }

    public static IReadOnlyList<string> Detect()
    {
        try
        {
            var names = new List<string?>();
            foreach (var process in Process.GetProcesses())
            {
                using (process)
                {
                    try { names.Add(process.ProcessName); }
                    catch (InvalidOperationException) { /* it ended meanwhile */ }
                }
            }
            return Match(names);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[UsbConflictDetector] {ex.Message}");
            return Array.Empty<string>();
        }
    }
}
