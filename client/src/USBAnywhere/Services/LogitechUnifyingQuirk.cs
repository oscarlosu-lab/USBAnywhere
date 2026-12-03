using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace USBAnywhere.Services;

/// <summary>
/// Post-attach HID quirk for Logitech Unifying DJ receivers (<c>046d:c52b</c>, <c>046d:c532</c>).
/// Linux hosts bind <c>hid-logitech-dj</c> and leave the dongle in proprietary DJ mode across
/// <c>usbip bind</c>; sending the short DJ switch-off report (<c>20 FF 80 00...</c>) on the
/// virtualized <c>MI_02</c> collection restores standard Windows HID reporting without affecting
/// local physical receivers.
/// </summary>
public static class LogitechUnifyingQuirk
{
    public static readonly Guid GuidDevInterfaceHid = new("4D1E55B2-F16F-11CF-88CB-001111000030");

    public const ushort LogitechVendorId = 0x046D;
    public const ushort UnifyingReceiverPid = 0xC52B;
    public const ushort UnifyingReceiver2Pid = 0xC532;

    public const byte ReportIdDjShort = 0x20;
    public const byte ReceiverDeviceIndex = 0xFF;
    public const byte ReportTypeCmdSwitch = 0x80;

    public const int MinimumDjShortReportLength = 15;
    public const int MaximumSafeOutputReportLength = 256;

    private const int HidpStatusSuccess = 0x00110000;
    private const int HidpReportTypeOutput = 1;

    private const uint CrSuccess = 0x00000000u;
    private const uint CrBufferSmall = 0x0000001Au;
    private const uint CmGetDeviceInterfaceListPresent = 0x00000000u;
    private const uint CmLocateDevnodeNormal = 0x00000000u;
    private const uint CmDrpHardwareId = 0x00000002u;
    private const uint CmDrpService = 0x00000005u;

    private const uint GenericRead = 0x80000000u;
    private const uint GenericWrite = 0x40000000u;
    private const uint FileShareRead = 0x00000001u;
    private const uint FileShareWrite = 0x00000002u;
    private const uint OpenExisting = 3u;
    private const uint FileAttributeNormal = 0x00000080u;

    private static readonly DevPropKey DevPropKeyDeviceInstanceId =
        new(new Guid("78C34FC8-104A-4ACA-9EA4-524D52996E57"), 256u);

    private static readonly int[] DefaultRetryDelaysMs = { 350, 500, 750, 1000, 1500 };
    internal static readonly TimeSpan DefaultDebounceWindow = TimeSpan.FromSeconds(2);

    private static readonly ConcurrentDictionary<string, DateTime> _recentlySwitched =
        new(StringComparer.OrdinalIgnoreCase);

    internal readonly record struct SwitchPassResult(int SwitchedCount, int DebouncedCount);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct DevPropKey
    {
        public readonly Guid FmtId;
        public readonly uint Pid;

        public DevPropKey(Guid fmtId, uint pid)
        {
            FmtId = fmtId;
            Pid = pid;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HiddAttributes
    {
        public uint Size;
        public ushort VendorId;
        public ushort ProductId;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct HidpCaps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort UsagePage;
        [FieldOffset(4)] public ushort InputReportByteLength;
        [FieldOffset(6)] public ushort OutputReportByteLength;
        [FieldOffset(8)] public ushort FeatureReportByteLength;
        [FieldOffset(44)] public ushort NumberLinkCollectionNodes;
        [FieldOffset(46)] public ushort NumberInputButtonCaps;
        [FieldOffset(48)] public ushort NumberInputValueCaps;
        [FieldOffset(50)] public ushort NumberInputDataIndices;
        [FieldOffset(52)] public ushort NumberOutputButtonCaps;
        [FieldOffset(54)] public ushort NumberOutputValueCaps;
        [FieldOffset(56)] public ushort NumberOutputDataIndices;
        [FieldOffset(58)] public ushort NumberFeatureButtonCaps;
        [FieldOffset(60)] public ushort NumberFeatureValueCaps;
        [FieldOffset(62)] public ushort NumberFeatureDataIndices;
    }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    internal struct HidpValueCaps
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(2)] public byte ReportId;
    }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    internal struct HidpButtonCaps
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(2)] public byte ReportId;
    }

    public static bool IsSupportedReceiver(ushort vendorId, ushort productId) =>
        vendorId == LogitechVendorId &&
        (productId == UnifyingReceiverPid || productId == UnifyingReceiver2Pid);

    public static bool IsSupportedReceiver(string? vendorId, string? productId)
    {
        if (!TryParseHexUshort(vendorId, out ushort vid) ||
            !TryParseHexUshort(productId, out ushort pid))
        {
            return false;
        }

        return IsSupportedReceiver(vid, pid);
    }

    public static bool IsSupportedHardwareId(string? hardwareId)
    {
        if (string.IsNullOrWhiteSpace(hardwareId))
        {
            return false;
        }

        string[] parts = hardwareId.Split(':');
        return parts.Length == 2 && IsSupportedReceiver(parts[0], parts[1]);
    }

    public static bool IsCandidateHidDevicePath(string? devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
        {
            return false;
        }

        if (!devicePath.Contains("mi_02", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return devicePath.Contains("vid_046d&pid_c52b", StringComparison.OrdinalIgnoreCase) ||
               devicePath.Contains("vid_046d&pid_c532", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsVhciAncestorMetadata(
        string? deviceInstanceId,
        string? serviceName,
        IReadOnlyList<string>? hardwareIds,
        string? activeVhciInstanceId = null)
    {
        if (!string.IsNullOrWhiteSpace(activeVhciInstanceId) &&
            string.Equals(deviceInstanceId, activeVhciInstanceId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(serviceName) &&
            serviceName.Trim().StartsWith("usbip", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (hardwareIds != null)
        {
            foreach (string hwId in hardwareIds)
            {
                if (string.IsNullOrWhiteSpace(hwId))
                {
                    continue;
                }

                if (hwId.Contains("USBIP_WIN2", StringComparison.OrdinalIgnoreCase) ||
                    hwId.Contains("USBIP_VHCI", StringComparison.OrdinalIgnoreCase) ||
                    hwId.Contains(@"ROOT\USBIP", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(deviceInstanceId) &&
            deviceInstanceId.Contains("USBIP", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static byte[] BuildSwitchToStandardHidReport(int outputReportByteLength)
    {
        if (outputReportByteLength < MinimumDjShortReportLength ||
            outputReportByteLength > MaximumSafeOutputReportLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(outputReportByteLength),
                outputReportByteLength,
                $"Output report length must be between {MinimumDjShortReportLength} and {MaximumSafeOutputReportLength} bytes.");
        }

        var report = new byte[outputReportByteLength];
        report[0] = ReportIdDjShort;
        report[1] = ReceiverDeviceIndex;
        report[2] = ReportTypeCmdSwitch;
        return report;
    }

    internal static bool ShouldSkipRecentlySwitched(
        IDictionary<string, DateTime> cache,
        string devicePath,
        DateTime nowUtc,
        TimeSpan window)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
        {
            return false;
        }

        return cache.TryGetValue(devicePath, out DateTime lastSwitchedUtc) &&
               (nowUtc - lastSwitchedUtc) < window;
    }

    internal static void MarkSwitched(
        IDictionary<string, DateTime> cache,
        string devicePath,
        DateTime nowUtc)
    {
        if (!string.IsNullOrWhiteSpace(devicePath))
        {
            cache[devicePath] = nowUtc;
        }
    }

    private static bool ShouldSkipRecentlySwitched(string devicePath, DateTime nowUtc)
    {
        if (_recentlySwitched.Count > 32)
        {
            TimeSpan staleAge = TimeSpan.FromTicks(DefaultDebounceWindow.Ticks * 4);
            foreach (var kvp in _recentlySwitched)
            {
                if ((nowUtc - kvp.Value) >= staleAge)
                {
                    _recentlySwitched.TryRemove(kvp.Key, out _);
                }
            }
        }

        return ShouldSkipRecentlySwitched(_recentlySwitched, devicePath, nowUtc, DefaultDebounceWindow);
    }

    public static Task<int> TrySwitchVirtualReceiversToStandardHidModeAsync(
        ILogger? logger = null,
        CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(0);
        }

        return TrySwitchVirtualReceiversCoreAsync(
            () => RunSingleWindowsPass(logger),
            DefaultRetryDelaysMs,
            logger,
            ct);
    }

    internal static async Task<int> TrySwitchVirtualReceiversCoreAsync(
        Func<SwitchPassResult> passRunner,
        int[] retryDelaysMs,
        ILogger? logger,
        CancellationToken ct)
    {
        foreach (int delay in retryDelaysMs)
        {
            ct.ThrowIfCancellationRequested();
            if (delay > 0)
            {
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }

            SwitchPassResult result;
            try
            {
                result = passRunner();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger?.LogDebug(ex, "Logitech Unifying HID switch pass failed.");
                continue;
            }

            if (result.SwitchedCount > 0 || result.DebouncedCount > 0)
            {
                return result.SwitchedCount;
            }
        }

        return 0;
    }

    private static SwitchPassResult RunSingleWindowsPass(ILogger? logger)
    {
        if (!OperatingSystem.IsWindows())
        {
            return default;
        }

        List<string> allHidPaths = EnumeratePresentHidInterfacePaths();
        if (allHidPaths.Count == 0)
        {
            return default;
        }

        var candidatePaths = new List<string>();
        foreach (string path in allHidPaths)
        {
            if (IsCandidateHidDevicePath(path))
            {
                candidatePaths.Add(path);
            }
        }

        if (candidatePaths.Count == 0)
        {
            return default;
        }

        string? activeVhciInstanceId = GetDeviceInterfaceInstanceId(VhciNativeClient.GetVhciDevicePath());
        int switchedCount = 0;
        int debouncedCount = 0;

        foreach (string path in candidatePaths)
        {
            if (!IsDeviceUnderUsbipVhci(path, activeVhciInstanceId))
            {
                continue;
            }

            DateTime nowUtc = DateTime.UtcNow;
            if (ShouldSkipRecentlySwitched(path, nowUtc))
            {
                debouncedCount++;
                continue;
            }

            if (TrySwitchSingleHidCollection(path, logger))
            {
                MarkSwitched(_recentlySwitched, path, nowUtc);
                switchedCount++;
            }
        }

        return new SwitchPassResult(switchedCount, debouncedCount);
    }

    private static bool TrySwitchSingleHidCollection(string devicePath, ILogger? logger)
    {
        using SafeFileHandle? handle = OpenHidDevice(devicePath);
        if (handle == null || handle.IsInvalid)
        {
            return false;
        }

        var attrs = new HiddAttributes { Size = (uint)Marshal.SizeOf<HiddAttributes>() };
        if (!HidD_GetAttributes(handle, ref attrs) || !IsSupportedReceiver(attrs.VendorId, attrs.ProductId))
        {
            return false;
        }

        if (!HidD_GetPreparsedData(handle, out IntPtr preparsed) || preparsed == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            if (HidP_GetCaps(preparsed, out HidpCaps caps) != HidpStatusSuccess)
            {
                return false;
            }

            if (caps.OutputReportByteLength < MinimumDjShortReportLength ||
                caps.OutputReportByteLength > MaximumSafeOutputReportLength)
            {
                return false;
            }

            if (!SupportsOutputReportId(preparsed, caps, ReportIdDjShort))
            {
                return false;
            }

            byte[] report = BuildSwitchToStandardHidReport(caps.OutputReportByteLength);
            if (!HidD_SetOutputReport(handle, report, (uint)report.Length))
            {
                int err = Marshal.GetLastWin32Error();
                logger?.LogDebug(
                    "HidD_SetOutputReport failed for virtual Logitech Unifying receiver ({Path}), Win32 error {Error}.",
                    devicePath,
                    err);
                return false;
            }

            logger?.LogInformation(
                "Switched virtual Logitech Unifying receiver ({Vid:X4}:{Pid:X4}) from DJ mode to standard HID mode.",
                attrs.VendorId,
                attrs.ProductId);
            return true;
        }
        finally
        {
            HidD_FreePreparsedData(preparsed);
        }
    }

    private static bool SupportsOutputReportId(IntPtr preparsed, HidpCaps caps, byte reportId)
    {
        if (caps.NumberOutputValueCaps > 0)
        {
            ushort valueCapCount = caps.NumberOutputValueCaps;
            var valueCaps = new HidpValueCaps[valueCapCount];
            if (HidP_GetValueCaps(HidpReportTypeOutput, valueCaps, ref valueCapCount, preparsed) == HidpStatusSuccess)
            {
                int limit = Math.Min((int)valueCapCount, valueCaps.Length);
                for (int i = 0; i < limit; i++)
                {
                    if (valueCaps[i].ReportId == reportId)
                    {
                        return true;
                    }
                }
            }
        }

        if (caps.NumberOutputButtonCaps > 0)
        {
            ushort buttonCapCount = caps.NumberOutputButtonCaps;
            var buttonCaps = new HidpButtonCaps[buttonCapCount];
            if (HidP_GetButtonCaps(HidpReportTypeOutput, buttonCaps, ref buttonCapCount, preparsed) == HidpStatusSuccess)
            {
                int limit = Math.Min((int)buttonCapCount, buttonCaps.Length);
                for (int i = 0; i < limit; i++)
                {
                    if (buttonCaps[i].ReportId == reportId)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static SafeFileHandle? OpenHidDevice(string devicePath)
    {
        uint[] accessMasks = { GenericRead | GenericWrite, GenericWrite, 0u };
        foreach (uint access in accessMasks)
        {
            SafeFileHandle handle = CreateFile(
                devicePath,
                access,
                FileShareRead | FileShareWrite,
                IntPtr.Zero,
                OpenExisting,
                FileAttributeNormal,
                IntPtr.Zero);

            if (!handle.IsInvalid)
            {
                return handle;
            }

            handle.Dispose();
        }

        return null;
    }

    private static List<string> EnumeratePresentHidInterfacePaths()
    {
        var paths = new List<string>();
        Guid hidGuid = GuidDevInterfaceHid;

        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (CM_Get_Device_Interface_List_Size(
                    out uint charCount,
                    ref hidGuid,
                    null,
                    CmGetDeviceInterfaceListPresent) != CrSuccess || charCount <= 1)
            {
                return paths;
            }

            var buffer = new char[charCount];
            uint cr = CM_Get_Device_Interface_List(
                ref hidGuid,
                null,
                buffer,
                charCount,
                CmGetDeviceInterfaceListPresent);

            if (cr == CrBufferSmall)
            {
                continue;
            }

            if (cr != CrSuccess)
            {
                return paths;
            }

            int start = 0;
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i] != '\0')
                {
                    continue;
                }

                if (i == start)
                {
                    break;
                }

                paths.Add(new string(buffer, start, i - start));
                start = i + 1;
            }

            return paths;
        }

        return paths;
    }

    private static bool IsDeviceUnderUsbipVhci(string devicePath, string? activeVhciInstanceId)
    {
        string? instanceId = GetDeviceInterfaceInstanceId(devicePath);
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            return false;
        }

        if (CM_Locate_DevNodeW(out uint currentNode, instanceId, CmLocateDevnodeNormal) != CrSuccess)
        {
            return false;
        }

        for (int hop = 0; hop < 12 && currentNode != 0; hop++)
        {
            string? nodeId = GetDeviceId(currentNode);
            string? serviceName = GetDevNodeRegistryString(currentNode, CmDrpService);
            List<string> hardwareIds = GetDevNodeRegistryMultiSz(currentNode, CmDrpHardwareId);

            if (IsVhciAncestorMetadata(nodeId, serviceName, hardwareIds, activeVhciInstanceId))
            {
                return true;
            }

            if (CM_Get_Parent(out uint parentNode, currentNode, 0u) != CrSuccess)
            {
                break;
            }

            currentNode = parentNode;
        }

        return false;
    }

    private static string? GetDeviceInterfaceInstanceId(string? deviceInterfacePath)
    {
        if (string.IsNullOrWhiteSpace(deviceInterfacePath))
        {
            return null;
        }

        DevPropKey key = DevPropKeyDeviceInstanceId;
        uint bufferSize = 0;
        uint cr = CM_Get_Device_Interface_PropertyW(
            deviceInterfacePath,
            ref key,
            out _,
            null,
            ref bufferSize,
            0u);

        if (cr != CrBufferSmall || bufferSize < 2)
        {
            return null;
        }

        var buffer = new byte[bufferSize];
        cr = CM_Get_Device_Interface_PropertyW(
            deviceInterfacePath,
            ref key,
            out _,
            buffer,
            ref bufferSize,
            0u);

        if (cr != CrSuccess || bufferSize < 2)
        {
            return null;
        }

        return MemoryMarshal.Cast<byte, char>(buffer.AsSpan(0, (int)bufferSize)).TrimEnd('\0').ToString();
    }

    private static string? GetDeviceId(uint devInst)
    {
        var buffer = new char[260];
        if (CM_Get_Device_IDW(devInst, buffer, (uint)buffer.Length, 0u) != CrSuccess)
        {
            return null;
        }

        int nul = Array.IndexOf(buffer, '\0');
        return nul >= 0 ? new string(buffer, 0, nul) : new string(buffer);
    }

    private static string? GetDevNodeRegistryString(uint devInst, uint property)
    {
        uint size = 0;
        uint cr = CM_Get_DevNode_Registry_PropertyW(devInst, property, out _, null, ref size, 0u);
        if (cr != CrBufferSmall || size < 2)
        {
            return null;
        }

        var buffer = new byte[size];
        cr = CM_Get_DevNode_Registry_PropertyW(devInst, property, out _, buffer, ref size, 0u);
        if (cr != CrSuccess || size < 2)
        {
            return null;
        }

        return MemoryMarshal.Cast<byte, char>(buffer.AsSpan(0, (int)size)).TrimEnd('\0').ToString();
    }

    private static List<string> GetDevNodeRegistryMultiSz(uint devInst, uint property)
    {
        var values = new List<string>();
        uint size = 0;
        uint cr = CM_Get_DevNode_Registry_PropertyW(devInst, property, out _, null, ref size, 0u);
        if (cr != CrBufferSmall || size < 2)
        {
            return values;
        }

        var buffer = new byte[size];
        cr = CM_Get_DevNode_Registry_PropertyW(devInst, property, out _, buffer, ref size, 0u);
        if (cr != CrSuccess || size < 2)
        {
            return values;
        }

        ReadOnlySpan<char> chars = MemoryMarshal.Cast<byte, char>(buffer.AsSpan(0, (int)size));
        int start = 0;
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] != '\0')
            {
                continue;
            }

            if (i == start)
            {
                break;
            }

            values.Add(chars.Slice(start, i - start).ToString());
            start = i + 1;
        }

        return values;
    }

    private static bool TryParseHexUshort(string? raw, out ushort value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string trimmed = raw.Trim();
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[2..];
        }

        return ushort.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_List_Size(
        out uint pulLen,
        ref Guid interfaceClassGuid,
        string? pDeviceID,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_List(
        ref Guid interfaceClassGuid,
        string? pDeviceID,
        [Out] char[] buffer,
        uint bufferLen,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_PropertyW(
        string pszDeviceInterface,
        ref DevPropKey propertyKey,
        out uint propertyType,
        [Out] byte[]? propertyBuffer,
        ref uint propertyBufferSize,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(
        out uint pdnDevInst,
        string pDeviceID,
        uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(
        out uint pdnDevInst,
        uint dnDevInst,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_IDW(
        uint dnDevInst,
        [Out] char[] buffer,
        uint bufferLen,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(
        uint dnDevInst,
        uint ulProperty,
        out uint pulRegDataType,
        [Out] byte[]? buffer,
        ref uint pulLength,
        uint ulFlags);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetAttributes(
        SafeFileHandle hidDeviceObject,
        ref HiddAttributes attributes);

    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(
        SafeFileHandle hidDeviceObject,
        out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetOutputReport(
        SafeFileHandle hidDeviceObject,
        byte[] reportBuffer,
        uint reportBufferLength);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(
        IntPtr preparsedData,
        out HidpCaps capabilities);

    [DllImport("hid.dll")]
    private static extern int HidP_GetValueCaps(
        int reportType,
        [Out] HidpValueCaps[] valueCaps,
        ref ushort valueCapsLength,
        IntPtr preparsedData);

    [DllImport("hid.dll")]
    private static extern int HidP_GetButtonCaps(
        int reportType,
        [Out] HidpButtonCaps[] buttonCaps,
        ref ushort buttonCapsLength,
        IntPtr preparsedData);
}
