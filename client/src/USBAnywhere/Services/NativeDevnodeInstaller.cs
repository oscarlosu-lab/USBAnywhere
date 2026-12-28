// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace USBAnywhere.Services;

public sealed record NativeDevnodeResult(
    bool Success,
    bool RebootRequired = false,
    int Win32Error = 0,
    int AffectedNodes = 0,
    string? ErrorMessage = null);

/// <summary>
/// Pure Win32 SetupAPI + newdev.dll helper for creating and removing ROOT-enumerated
/// virtual USB/IP host controller device nodes (replacing external devnode.exe).
/// </summary>
public static class NativeDevnodeInstaller
{
    private const uint DIGCF_ALLCLASSES = 0x00000004;
    private const uint DICD_GENERATE_ID = 0x00000001;
    private const uint SPDRP_HARDWAREID = 0x00000001;
    private const uint DIF_REMOVE = 0x00000005;
    private const uint DIF_REGISTERDEVICE = 0x00000019;
    private const uint DI_REMOVEDEVICE_GLOBAL = 0x00000001;
    private const uint INSTALLFLAG_FORCE = 0x00000001;

    private const int ERROR_NO_MORE_ITEMS = 259;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;
    private const int MAX_CLASS_NAME_LEN = 32;

    private static readonly IntPtr InvalidHandleValue = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    internal struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SP_CLASSINSTALL_HEADER
    {
        public uint cbSize;
        public uint InstallFunction;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SP_REMOVEDEVICE_PARAMS
    {
        public SP_CLASSINSTALL_HEADER ClassInstallHeader;
        public uint Scope;
        public uint HwProfile;
    }

    /// <summary>
    /// Encodes a single string as a Windows REG_MULTI_SZ UTF-16LE buffer terminated by two NUL chars.
    /// </summary>
    internal static byte[] EncodeMultiSzUnicode(string value)
    {
        if (string.IsNullOrEmpty(value))
            return new byte[4];

        return Encoding.Unicode.GetBytes(value + "\0\0");
    }

    /// <summary>
    /// Parses a Windows REG_MULTI_SZ UTF-16LE buffer into its non-empty string entries.
    /// </summary>
    internal static string[] ParseMultiSzUnicode(ReadOnlySpan<byte> buffer)
    {
        var result = new List<string>();
        int charCount = buffer.Length / 2;
        if (charCount <= 0)
            return result.ToArray();

        int start = 0;
        for (int i = 0; i < charCount; i++)
        {
            char ch = (char)(buffer[i * 2] | (buffer[(i * 2) + 1] << 8));
            if (ch == '\0')
            {
                if (i == start)
                    break;

                string entry = Encoding.Unicode.GetString(buffer.Slice(start * 2, (i - start) * 2));
                if (entry.Length > 0)
                    result.Add(entry);
                start = i + 1;
            }
        }

        if (start < charCount)
        {
            string tail = Encoding.Unicode.GetString(buffer.Slice(start * 2, (charCount - start) * 2)).TrimEnd('\0');
            if (tail.Length > 0)
                result.Add(tail);
        }

        return result.ToArray();
    }

    /// <summary>
    /// Case-insensitive check for whether a REG_MULTI_SZ hardware ID buffer contains the target ID.
    /// </summary>
    internal static bool ContainsHardwareId(ReadOnlySpan<byte> multiSzBuffer, string targetHardwareId)
    {
        if (string.IsNullOrWhiteSpace(targetHardwareId) || multiSzBuffer.Length < 2)
            return false;

        string target = targetHardwareId.Trim();
        foreach (var entry in ParseMultiSzUnicode(multiSzBuffer))
        {
            if (string.Equals(entry.Trim(), target, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static readonly object _devnodeLock = new();

    /// <summary>
    /// Removes all ROOT-enumerated device nodes matching <paramref name="hardwareId"/>.
    /// Returns Success=true with AffectedNodes=0 when no matching node exists.
    /// </summary>
    public static NativeDevnodeResult RemoveRootDeviceNodes(string hardwareId)
    {
        lock (_devnodeLock)
            return RemoveRootDeviceNodesCore(hardwareId);
    }

    private static NativeDevnodeResult RemoveRootDeviceNodesCore(string hardwareId)
    {
        if (string.IsNullOrWhiteSpace(hardwareId))
        {
            return new NativeDevnodeResult(false, ErrorMessage: "Hardware ID must not be empty.");
        }

        if (!OperatingSystem.IsWindows())
        {
            return new NativeDevnodeResult(false, ErrorMessage: "SetupAPI device removal is only supported on Windows.");
        }

        IntPtr devInfoSet = SetupDiGetClassDevsW(IntPtr.Zero, "ROOT", IntPtr.Zero, DIGCF_ALLCLASSES);
        if (devInfoSet == InvalidHandleValue || devInfoSet == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            return new NativeDevnodeResult(false, Win32Error: err, ErrorMessage: $"SetupDiGetClassDevsW failed (Win32 error {err}).");
        }

        int removedCount = 0;
        int lastError = 0;
        try
        {
            uint index = 0;
            while (true)
            {
                var devInfoData = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (!SetupDiEnumDeviceInfo(devInfoSet, index++, ref devInfoData))
                {
                    int enumErr = Marshal.GetLastWin32Error();
                    if (enumErr != ERROR_NO_MORE_ITEMS)
                        lastError = enumErr;
                    break;
                }

                byte[]? hwIdBytes = ReadDeviceRegistryProperty(devInfoSet, ref devInfoData, SPDRP_HARDWAREID);
                if (hwIdBytes == null || !ContainsHardwareId(hwIdBytes, hardwareId))
                    continue;

                if (RemoveDeviceNode(devInfoSet, ref devInfoData, out int removeErr))
                {
                    removedCount++;
                }
                else
                {
                    lastError = removeErr;
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(devInfoSet);
        }

        if (lastError != 0)
        {
            return new NativeDevnodeResult(
                false,
                Win32Error: lastError,
                AffectedNodes: removedCount,
                ErrorMessage: $"Failed removing device node '{hardwareId}' (Win32 error {lastError}).");
        }

        return new NativeDevnodeResult(true, AffectedNodes: removedCount);
    }

    /// <summary>
    /// Creates a ROOT-enumerated device node for <paramref name="hardwareId"/> and binds <paramref name="infPath"/>
    /// via UpdateDriverForPlugAndPlayDevicesW. Rolls back the created devnode if driver installation fails.
    /// </summary>
    public static NativeDevnodeResult InstallRootDeviceNode(string infPath, string hardwareId)
    {
        lock (_devnodeLock)
            return InstallRootDeviceNodeCore(infPath, hardwareId);
    }

    private static NativeDevnodeResult InstallRootDeviceNodeCore(string infPath, string hardwareId)
    {
        if (string.IsNullOrWhiteSpace(infPath))
            return new NativeDevnodeResult(false, ErrorMessage: "INF path must not be empty.");

        if (string.IsNullOrWhiteSpace(hardwareId))
            return new NativeDevnodeResult(false, ErrorMessage: "Hardware ID must not be empty.");

        string fullInfPath;
        try
        {
            fullInfPath = Path.GetFullPath(infPath);
        }
        catch (Exception ex)
        {
            return new NativeDevnodeResult(false, ErrorMessage: $"Invalid INF path: {ex.Message}");
        }

        if (!fullInfPath.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
            return new NativeDevnodeResult(false, ErrorMessage: "Driver path must reference a .inf file.");

        if (!File.Exists(fullInfPath))
            return new NativeDevnodeResult(false, ErrorMessage: $"INF file not found: {fullInfPath}");

        if ((File.GetAttributes(fullInfPath) & FileAttributes.ReparsePoint) != 0)
            return new NativeDevnodeResult(false, ErrorMessage: "INF file must not be a reparse point or symlink.");

        if (!OperatingSystem.IsWindows())
            return new NativeDevnodeResult(false, ErrorMessage: "SetupAPI device installation is only supported on Windows.");

        var classNameBuilder = new StringBuilder(MAX_CLASS_NAME_LEN);
        if (!SetupDiGetINFClassW(fullInfPath, out Guid classGuid, classNameBuilder, (uint)classNameBuilder.Capacity, out _))
        {
            int err = Marshal.GetLastWin32Error();
            return new NativeDevnodeResult(false, Win32Error: err, ErrorMessage: $"SetupDiGetINFClassW failed (Win32 error {err}).");
        }

        string className = classNameBuilder.ToString();
        IntPtr devInfoSet = SetupDiCreateDeviceInfoList(ref classGuid, IntPtr.Zero);
        if (devInfoSet == InvalidHandleValue || devInfoSet == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            return new NativeDevnodeResult(false, Win32Error: err, ErrorMessage: $"SetupDiCreateDeviceInfoList failed (Win32 error {err}).");
        }

        try
        {
            var devInfoData = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            if (!SetupDiCreateDeviceInfoW(devInfoSet, className, ref classGuid, null, IntPtr.Zero, DICD_GENERATE_ID, ref devInfoData))
            {
                int err = Marshal.GetLastWin32Error();
                return new NativeDevnodeResult(false, Win32Error: err, ErrorMessage: $"SetupDiCreateDeviceInfoW failed (Win32 error {err}).");
            }

            byte[] hwIdMultiSz = EncodeMultiSzUnicode(hardwareId);
            if (!SetupDiSetDeviceRegistryPropertyW(devInfoSet, ref devInfoData, SPDRP_HARDWAREID, hwIdMultiSz, (uint)hwIdMultiSz.Length))
            {
                int err = Marshal.GetLastWin32Error();
                return new NativeDevnodeResult(false, Win32Error: err, ErrorMessage: $"SetupDiSetDeviceRegistryPropertyW failed (Win32 error {err}).");
            }

            if (!SetupDiCallClassInstaller(DIF_REGISTERDEVICE, devInfoSet, ref devInfoData))
            {
                int err = Marshal.GetLastWin32Error();
                return new NativeDevnodeResult(false, Win32Error: err, ErrorMessage: $"SetupDiCallClassInstaller(DIF_REGISTERDEVICE) failed (Win32 error {err}).");
            }

            bool updated = UpdateDriverForPlugAndPlayDevicesW(IntPtr.Zero, hardwareId, fullInfPath, INSTALLFLAG_FORCE, out bool rebootRequired);
            if (!updated)
            {
                int err = Marshal.GetLastWin32Error();
                // Roll back the registered node so no orphaned broken device stays in Device Manager.
                RemoveDeviceNode(devInfoSet, ref devInfoData, out _);
                return new NativeDevnodeResult(
                    false,
                    RebootRequired: rebootRequired,
                    Win32Error: err,
                    ErrorMessage: $"UpdateDriverForPlugAndPlayDevicesW failed (Win32 error {err}).");
            }

            return new NativeDevnodeResult(true, RebootRequired: rebootRequired, AffectedNodes: 1);
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(devInfoSet);
        }
    }

    private static bool RemoveDeviceNode(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfoData, out int win32Error)
    {
        var removeParams = new SP_REMOVEDEVICE_PARAMS
        {
            ClassInstallHeader = new SP_CLASSINSTALL_HEADER
            {
                cbSize = (uint)Marshal.SizeOf<SP_CLASSINSTALL_HEADER>(),
                InstallFunction = DIF_REMOVE
            },
            Scope = DI_REMOVEDEVICE_GLOBAL,
            HwProfile = 0
        };

        if (!SetupDiSetClassInstallParamsW(devInfoSet, ref devInfoData, ref removeParams, (uint)Marshal.SizeOf<SP_REMOVEDEVICE_PARAMS>()))
        {
            win32Error = Marshal.GetLastWin32Error();
            return false;
        }

        if (!SetupDiCallClassInstaller(DIF_REMOVE, devInfoSet, ref devInfoData))
        {
            win32Error = Marshal.GetLastWin32Error();
            return false;
        }

        win32Error = 0;
        return true;
    }

    private static byte[]? ReadDeviceRegistryProperty(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfoData, uint property)
    {
        uint requiredSize = 0;
        SetupDiGetDeviceRegistryPropertyW(devInfoSet, ref devInfoData, property, out _, null, 0, out requiredSize);
        int err = Marshal.GetLastWin32Error();
        if (err != ERROR_INSUFFICIENT_BUFFER || requiredSize == 0 || requiredSize > 65536)
            return null;

        var buffer = new byte[requiredSize];
        if (!SetupDiGetDeviceRegistryPropertyW(devInfoSet, ref devInfoData, property, out _, buffer, requiredSize, out _))
            return null;

        return buffer;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetINFClassW(
        string infName,
        out Guid classGuid,
        StringBuilder className,
        uint classNameSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr SetupDiCreateDeviceInfoList(
        ref Guid classGuid,
        IntPtr hwndParent);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiCreateDeviceInfoW(
        IntPtr deviceInfoSet,
        string deviceName,
        ref Guid classGuid,
        string? deviceDescription,
        IntPtr hwndParent,
        uint creationFlags,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiSetDeviceRegistryPropertyW(
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        uint property,
        byte[] propertyBuffer,
        uint propertyBufferSize);

    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiSetClassInstallParamsW(
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        ref SP_REMOVEDEVICE_PARAMS classInstallParams,
        uint classInstallParamsSize);

    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiCallClassInstaller(
        uint installFunction,
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr SetupDiGetClassDevsW(
        IntPtr classGuid,
        string? enumerator,
        IntPtr hwndParent,
        uint flags);

    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(
        IntPtr deviceInfoSet,
        uint memberIndex,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceRegistryPropertyW(
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        uint property,
        out uint propertyRegDataType,
        byte[]? propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("newdev.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateDriverForPlugAndPlayDevicesW(
        IntPtr hwndParent,
        string hardwareId,
        string fullInfPath,
        uint installFlags,
        [MarshalAs(UnmanagedType.Bool)] out bool bRebootRequired);
}
