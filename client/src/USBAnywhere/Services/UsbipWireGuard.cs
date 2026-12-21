using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace USBAnywhere.Services;

public readonly struct UsbipCmdSubmitHeader
{
    public uint SeqNum { get; init; }
    public uint DevId { get; init; }
    public uint Direction { get; init; }
    public uint Endpoint { get; init; }
    public uint TransferFlags { get; init; }
    public uint TransferBufferLength { get; init; }
    public uint StartFrame { get; init; }
    public int NumberOfPackets { get; init; }
    public uint Interval { get; init; }
}

/// <summary>
/// Allocation-free USB/IP wire header validation, empty DEVLIST encoding,
/// High-Speed polling interval conversion, and fragmented stream reader helpers.
/// </summary>
public static class UsbipWireGuard
{
    public const ushort ProtocolVersion = 0x0111;
    public const ushort OpRepDevlist = 0x0005;
    public const uint CmdSubmit = 0x00000001u;
    public const uint StatusOk = 0x00000000u;

    public const int OpRepDevlistHeaderSize = 12;
    public const int CmdSubmitHeaderSize = 48;
    public const uint MaxTransferBufferLength = 1_048_576u;
    public const int MaxIsoPackets = 1024;
    public const uint MaxDevlistDevices = 128u;
    public const int IsoDescriptorSize = 16;

    public static bool TryWriteEmptyDevlistReply(Span<byte> destination, out int bytesWritten)
    {
        if (destination.Length < OpRepDevlistHeaderSize)
        {
            bytesWritten = 0;
            return false;
        }

        BinaryPrimitives.WriteUInt16BigEndian(destination.Slice(0, 2), ProtocolVersion);
        BinaryPrimitives.WriteUInt16BigEndian(destination.Slice(2, 2), OpRepDevlist);
        BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(4, 4), StatusOk);
        BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(8, 4), 0u);
        bytesWritten = OpRepDevlistHeaderSize;
        return true;
    }

    public static bool TryParseOpRepDevlistHeader(ReadOnlySpan<byte> buffer, out uint status, out uint deviceCount)
    {
        status = 0;
        deviceCount = 0;
        if (buffer.Length < OpRepDevlistHeaderSize)
        {
            return false;
        }

        ushort version = BinaryPrimitives.ReadUInt16BigEndian(buffer.Slice(0, 2));
        ushort opcode = BinaryPrimitives.ReadUInt16BigEndian(buffer.Slice(2, 2));
        if (version != ProtocolVersion || opcode != OpRepDevlist)
        {
            return false;
        }

        status = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(4, 4));
        deviceCount = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(8, 4));
        return deviceCount <= MaxDevlistDevices;
    }

    public static bool IsValidIsoPacketCount(int numberOfPackets) =>
        numberOfPackets == 0 || numberOfPackets == -1 || (numberOfPackets > 0 && numberOfPackets <= MaxIsoPackets);

    public static bool TryParseCmdSubmitHeader(ReadOnlySpan<byte> buffer, out UsbipCmdSubmitHeader header)
    {
        header = default;
        if (buffer.Length < CmdSubmitHeaderSize)
        {
            return false;
        }

        uint command = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(0, 4));
        if (command != CmdSubmit)
        {
            return false;
        }

        uint direction = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(12, 4));
        if (direction > 1u)
        {
            return false;
        }

        uint transferLength = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(24, 4));
        if (transferLength > MaxTransferBufferLength)
        {
            return false;
        }

        int numberOfPackets = BinaryPrimitives.ReadInt32BigEndian(buffer.Slice(32, 4));
        if (!IsValidIsoPacketCount(numberOfPackets))
        {
            return false;
        }

        header = new UsbipCmdSubmitHeader
        {
            SeqNum = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(4, 4)),
            DevId = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(8, 4)),
            Direction = direction,
            Endpoint = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(16, 4)),
            TransferFlags = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(20, 4)),
            TransferBufferLength = transferLength,
            StartFrame = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(28, 4)),
            NumberOfPackets = numberOfPackets,
            Interval = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice(36, 4))
        };
        return true;
    }

    public static bool TryValidateOutPayloadFrame(in UsbipCmdSubmitHeader header, int availablePayloadBytes)
    {
        if (availablePayloadBytes < 0)
        {
            return false;
        }

        long required = header.Direction == 0u ? header.TransferBufferLength : 0L;
        if (header.NumberOfPackets > 0)
        {
            required += (long)header.NumberOfPackets * IsoDescriptorSize;
        }

        return required <= MaxTransferBufferLength + ((long)MaxIsoPackets * IsoDescriptorSize)
               && availablePayloadBytes >= required;
    }

    public static byte SanitizeHighSpeedInterval(byte bInterval) =>
        bInterval == 0 ? (byte)1 : (bInterval > 16 ? (byte)16 : bInterval);

    public static int EffectivePollIntervalMicroseconds(byte endpointType, byte bInterval, bool isHighSpeed)
    {
        if (endpointType != 1 && endpointType != 3)
        {
            return 0;
        }

        if (isHighSpeed)
        {
            byte clamped = SanitizeHighSpeedInterval(bInterval);
            return (1 << (clamped - 1)) * 125;
        }

        int linearMs = bInterval == 0 ? 1 : bInterval;
        return linearMs * 1000;
    }

    public static async Task<bool> ReadExactAsync(Stream stream, Memory<byte> buffer, CancellationToken ct = default)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.Slice(offset), ct).ConfigureAwait(false);
            if (read <= 0)
            {
                return false;
            }
            offset += read;
        }
        return true;
    }
}