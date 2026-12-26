// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using USBAnywhere.Models;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Services;

/// <summary>
/// Pure async TCP client for USB/IP v0x0111 OP_REQ_DEVLIST (0x8005) / OP_REP_DEVLIST (0x0005).
/// Eliminates spawning external usbipw.exe / usbip.exe for remote device discovery.
/// </summary>
public static class UsbipProtocolClient
{
    public const ushort OpReqDevlist = 0x8005;
    public const int OpReqDevlistSize = 8;
    public const int ExportedDeviceStructSize = 312;
    public const int InterfaceDescriptorSize = 4;
    public const int MaxInterfacesPerDevice = 32;

    private const int BusIdOffset = 256;
    private const int BusIdLength = 32;
    private const int VendorIdOffset = 300;
    private const int ProductIdOffset = 302;
    private const int BcdDeviceOffset = 304;
    private const int DeviceClassOffset = 306;
    private const int NumInterfacesOffset = 311;

    /// <summary>
    /// Writes the 8-byte big-endian OP_REQ_DEVLIST request packet into <paramref name="destination"/>.
    /// </summary>
    internal static void WriteOpReqDevlist(Span<byte> destination)
    {
        if (destination.Length < OpReqDevlistSize)
            throw new ArgumentException($"Destination buffer must be at least {OpReqDevlistSize} bytes.", nameof(destination));

        BinaryPrimitives.WriteUInt16BigEndian(destination.Slice(0, 2), UsbipWireGuard.ProtocolVersion);
        BinaryPrimitives.WriteUInt16BigEndian(destination.Slice(2, 2), OpReqDevlist);
        BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(4, 4), 0u);
    }

    /// <summary>
    /// Connects to a USB/IP server and retrieves all currently exported devices via OP_REQ_DEVLIST.
    /// </summary>
    public static async Task<List<UsbDevice>> ListExportedDevicesAsync(
        string host,
        int port = InputValidator.DefaultUsbipPort,
        IUsbIdsService? usbIds = null,
        int timeoutMs = 10000,
        CancellationToken ct = default,
        ILogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(host) || !InputValidator.IsValidTcpPort(port))
            return new List<UsbDevice>();

        int clampedTimeout = Math.Clamp(timeoutMs, 250, 30000);
        string remoteLabel = InputValidator.FormatHostPort(host, port);

        try
        {
            using var tcp = new TcpClient { NoDelay = true };
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linkedCts.CancelAfter(clampedTimeout);

            await tcp.ConnectAsync(host, port, linkedCts.Token).ConfigureAwait(false);
            using var stream = tcp.GetStream();

            var request = new byte[OpReqDevlistSize];
            WriteOpReqDevlist(request);
            await stream.WriteAsync(request, linkedCts.Token).ConfigureAwait(false);
            await stream.FlushAsync(linkedCts.Token).ConfigureAwait(false);

            return await ReadDevlistReplyAsync(stream, remoteLabel, usbIds, linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger?.LogDebug("OP_REQ_DEVLIST timeout ({Timeout}ms) connecting to {Target}", clampedTimeout, remoteLabel);
            return new List<UsbDevice>();
        }
        catch (Exception ex) when (ex is SocketException or IOException)
        {
            logger?.LogDebug("OP_REQ_DEVLIST failed for {Target}: {Message}", remoteLabel, ex.Message);
            return new List<UsbDevice>();
        }
    }

    /// <summary>
    /// Parses an OP_REP_DEVLIST response stream (tolerant to fragmented TCP reads).
    /// Fails closed on malformed headers, oversized counts, or truncated records.
    /// </summary>
    internal static async Task<List<UsbDevice>> ReadDevlistReplyAsync(
        Stream stream,
        string remoteServerLabel,
        IUsbIdsService? usbIds = null,
        CancellationToken ct = default)
    {
        var devices = new List<UsbDevice>();
        var header = new byte[UsbipWireGuard.OpRepDevlistHeaderSize];
        if (!await UsbipWireGuard.ReadExactAsync(stream, header, ct).ConfigureAwait(false))
            return devices;

        if (!UsbipWireGuard.TryParseOpRepDevlistHeader(header, out uint status, out uint numDevices))
            return devices;

        if (status != UsbipWireGuard.StatusOk || numDevices == 0)
            return devices;

        var deviceBuf = new byte[ExportedDeviceStructSize];
        var ifaceBuf = new byte[MaxInterfacesPerDevice * InterfaceDescriptorSize];

        for (uint i = 0; i < numDevices; i++)
        {
            if (!await UsbipWireGuard.ReadExactAsync(stream, deviceBuf, ct).ConfigureAwait(false))
                break;

            byte numInterfaces = deviceBuf[NumInterfacesOffset];
            if (numInterfaces > MaxInterfacesPerDevice)
                return new List<UsbDevice>();

            byte firstInterfaceClass = 0;
            if (numInterfaces > 0)
            {
                int ifaceBytes = numInterfaces * InterfaceDescriptorSize;
                if (!await UsbipWireGuard.ReadExactAsync(stream, ifaceBuf.AsMemory(0, ifaceBytes), ct).ConfigureAwait(false))
                    break;

                for (int ifIdx = 0; ifIdx < numInterfaces; ifIdx++)
                {
                    byte ifaceClass = ifaceBuf[ifIdx * InterfaceDescriptorSize];
                    if (ifaceClass != 0)
                    {
                        firstInterfaceClass = ifaceClass;
                        break;
                    }
                }
            }

            string busId = ReadAsciiZ(deviceBuf.AsSpan(BusIdOffset, BusIdLength));
            if (!InputValidator.IsValidBusId(busId))
                continue;

            ushort vid = BinaryPrimitives.ReadUInt16BigEndian(deviceBuf.AsSpan(VendorIdOffset, 2));
            ushort pid = BinaryPrimitives.ReadUInt16BigEndian(deviceBuf.AsSpan(ProductIdOffset, 2));
            ushort bcdDevice = BinaryPrimitives.ReadUInt16BigEndian(deviceBuf.AsSpan(BcdDeviceOffset, 2));
            byte deviceClass = deviceBuf[DeviceClassOffset];

            string vidHex = vid.ToString("x4");
            string pidHex = pid.ToString("x4");
            string revision = FormatBcdDevice(bcdDevice);
            string description = ResolveDescription(vidHex, pidHex, deviceClass, firstInterfaceClass, usbIds);

            devices.Add(new UsbDevice
            {
                BusId = busId,
                HardwareId = $"{vidHex}:{pidHex}",
                Revision = revision,
                Description = description,
                RemoteIp = remoteServerLabel,
                ServerIP = remoteServerLabel,
                IsConnected = false
            });
        }

        return devices;
    }

    internal static string FormatBcdDevice(ushort bcdDevice) =>
        bcdDevice.ToString("X4");

    private static string ResolveDescription(
        string vidHex,
        string pidHex,
        byte deviceClass,
        byte firstInterfaceClass,
        IUsbIdsService? usbIds)
    {
        if (usbIds != null)
        {
            string lookedUp = usbIds.GetDeviceDescription(vidHex, pidHex);
            if (!string.IsNullOrWhiteSpace(lookedUp) &&
                !lookedUp.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                return lookedUp;
            }
        }

        byte effectiveClass = deviceClass != 0 && deviceClass != 0xEF ? deviceClass : firstInterfaceClass;
        return effectiveClass switch
        {
            0x01 => "USB Audio Device",
            0x02 => "USB CDC / Serial Device",
            0x03 => "USB HID Device",
            0x05 => "USB Physical Device",
            0x06 => "USB Imaging / Camera Device",
            0x07 => "USB Printer",
            0x08 => "USB Mass Storage Device",
            0x09 => "USB Hub",
            0x0A => "USB CDC Data Device",
            0x0B => "USB Smart Card Reader",
            0x0E => "USB Video / Camera Device",
            0xE0 => "USB Wireless / Bluetooth Adapter",
            0xFF => "USB Vendor-Specific Device",
            _ => "USB Device"
        };
    }

    private static string ReadAsciiZ(ReadOnlySpan<byte> src)
    {
        int nullIdx = src.IndexOf((byte)0);
        var slice = nullIdx >= 0 ? src[..nullIdx] : src;
        return Encoding.ASCII.GetString(slice).Trim();
    }
}
