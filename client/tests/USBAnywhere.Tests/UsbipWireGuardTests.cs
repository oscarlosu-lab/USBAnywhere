using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class UsbipWireGuardTests
{
    private sealed class OneByteChunkStream : Stream
    {
        private readonly byte[] _data;
        private int _pos;

        public OneByteChunkStream(byte[] data) => _data = data;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= _data.Length || count <= 0) return 0;
            buffer[offset] = _data[_pos++];
            return 1;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_pos >= _data.Length || buffer.Length == 0) return ValueTask.FromResult(0);
            buffer.Span[0] = _data[_pos++];
            return ValueTask.FromResult(1);
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static byte[] BuildSubmitHeader(uint seq, uint dir, uint len, int isoPackets = 0)
    {
        var buf = new byte[UsbipWireGuard.CmdSubmitHeaderSize];
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(0, 4), UsbipWireGuard.CmdSubmit);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(4, 4), seq);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(8, 4), 1u);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(12, 4), dir);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(16, 4), 2u);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(24, 4), len);
        BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(32, 4), isoPackets);
        return buf;
    }

    [Fact]
    public void EmptyDevlistReply_RoundTripsAndRejectsOversizedCount()
    {
        Span<byte> buf = stackalloc byte[UsbipWireGuard.OpRepDevlistHeaderSize];
        Assert.True(UsbipWireGuard.TryWriteEmptyDevlistReply(buf, out int written));
        Assert.Equal(12, written);
        Assert.True(UsbipWireGuard.TryParseOpRepDevlistHeader(buf, out uint status, out uint count));
        Assert.Equal(0u, status);
        Assert.Equal(0u, count);

        Assert.False(UsbipWireGuard.TryParseOpRepDevlistHeader(buf.Slice(0, 11), out _, out _));

        BinaryPrimitives.WriteUInt32BigEndian(buf.Slice(8, 4), UsbipWireGuard.MaxDevlistDevices + 1u);
        Assert.False(UsbipWireGuard.TryParseOpRepDevlistHeader(buf, out _, out _));
    }

    [Fact]
    public void CmdSubmitHeader_RejectsTruncatedAndOversizedFrames()
    {
        var valid = BuildSubmitHeader(99u, 0u, 64u, 0);
        Assert.True(UsbipWireGuard.TryParseCmdSubmitHeader(valid, out var hdr));
        Assert.Equal(99u, hdr.SeqNum);
        Assert.True(UsbipWireGuard.TryValidateOutPayloadFrame(hdr, 64));
        Assert.False(UsbipWireGuard.TryValidateOutPayloadFrame(hdr, 63));

        Assert.False(UsbipWireGuard.TryParseCmdSubmitHeader(valid.AsSpan(0, 47), out _));
        Assert.False(UsbipWireGuard.TryParseCmdSubmitHeader(BuildSubmitHeader(1u, 2u, 64u), out _));
        Assert.False(UsbipWireGuard.TryParseCmdSubmitHeader(BuildSubmitHeader(1u, 0u, UsbipWireGuard.MaxTransferBufferLength + 1u), out _));
        Assert.False(UsbipWireGuard.TryParseCmdSubmitHeader(BuildSubmitHeader(1u, 1u, 64u, -2), out _));
        Assert.False(UsbipWireGuard.TryParseCmdSubmitHeader(BuildSubmitHeader(1u, 1u, 64u, UsbipWireGuard.MaxIsoPackets + 1), out _));
    }

    [Fact]
    public async Task ReadExactAsync_HandlesOneByteFragmentedTcpReadsAndEof()
    {
        var raw = BuildSubmitHeader(7u, 1u, 32u);
        using var stream = new OneByteChunkStream(raw);
        var dest = new byte[UsbipWireGuard.CmdSubmitHeaderSize];
        Assert.True(await UsbipWireGuard.ReadExactAsync(stream, dest));
        Assert.True(UsbipWireGuard.TryParseCmdSubmitHeader(dest, out var hdr));
        Assert.Equal(7u, hdr.SeqNum);

        var extra = new byte[1];
        Assert.False(await UsbipWireGuard.ReadExactAsync(stream, extra));
    }

    [Fact]
    public void HighSpeedBInterval_UsesExponentialMicroframeFormula()
    {
        Assert.Equal(125, UsbipWireGuard.EffectivePollIntervalMicroseconds(3, 1, isHighSpeed: true));
        Assert.Equal(1000, UsbipWireGuard.EffectivePollIntervalMicroseconds(3, 4, isHighSpeed: true));
        Assert.Equal(4_096_000, UsbipWireGuard.EffectivePollIntervalMicroseconds(3, 16, isHighSpeed: true));
        Assert.Equal(125, UsbipWireGuard.EffectivePollIntervalMicroseconds(3, 0, isHighSpeed: true));
        Assert.Equal(4_096_000, UsbipWireGuard.EffectivePollIntervalMicroseconds(3, 250, isHighSpeed: true));
        Assert.Equal(8000, UsbipWireGuard.EffectivePollIntervalMicroseconds(3, 8, isHighSpeed: false));
        Assert.Equal(0, UsbipWireGuard.EffectivePollIntervalMicroseconds(2, 4, isHighSpeed: true));
    }

    [Fact]
    public void HotPathValidation_DoesNotAllocate()
    {
        var header = BuildSubmitHeader(12u, 0u, 16u);
        Span<byte> devlist = stackalloc byte[UsbipWireGuard.OpRepDevlistHeaderSize];

        // Warmup JIT
        Assert.True(UsbipWireGuard.TryWriteEmptyDevlistReply(devlist, out _));
        Assert.True(UsbipWireGuard.TryParseOpRepDevlistHeader(devlist, out _, out _));
        Assert.True(UsbipWireGuard.TryParseCmdSubmitHeader(header, out _));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            UsbipWireGuard.TryWriteEmptyDevlistReply(devlist, out _);
            UsbipWireGuard.TryParseOpRepDevlistHeader(devlist, out _, out _);
            UsbipWireGuard.TryParseCmdSubmitHeader(header, out var h);
            UsbipWireGuard.TryValidateOutPayloadFrame(h, 16);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }
}