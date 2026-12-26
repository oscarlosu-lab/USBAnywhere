using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

public class UsbipProtocolClientTests
{
    private static byte[] BuildDevlistDeviceRecord(
        string busId,
        ushort vid,
        ushort pid,
        ushort bcdDevice,
        byte deviceClass,
        params byte[] interfaceClasses)
    {
        var total = UsbipProtocolClient.ExportedDeviceStructSize + (interfaceClasses.Length * UsbipProtocolClient.InterfaceDescriptorSize);
        var buf = new byte[total];
        Encoding.ASCII.GetBytes(busId).CopyTo(buf, 256);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(300, 2), vid);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(302, 2), pid);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(304, 2), bcdDevice);
        buf[306] = deviceClass;
        buf[311] = (byte)interfaceClasses.Length;

        for (int i = 0; i < interfaceClasses.Length; i++)
        {
            buf[UsbipProtocolClient.ExportedDeviceStructSize + (i * 4)] = interfaceClasses[i];
        }
        return buf;
    }

    private static byte[] BuildDevlistReply(uint status, uint numDevices, params byte[][] records)
    {
        using var ms = new MemoryStream();
        var header = new byte[UsbipWireGuard.OpRepDevlistHeaderSize];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0, 2), UsbipWireGuard.ProtocolVersion);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2, 2), UsbipWireGuard.OpRepDevlist);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), status);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), numDevices);
        ms.Write(header);
        foreach (var rec in records)
            ms.Write(rec);
        return ms.ToArray();
    }

    [Fact]
    public void WriteOpReqDevlist_ProducesExactWireHeader()
    {
        var req = new byte[UsbipProtocolClient.OpReqDevlistSize];
        UsbipProtocolClient.WriteOpReqDevlist(req);
        Assert.Equal(new byte[] { 0x01, 0x11, 0x80, 0x05, 0x00, 0x00, 0x00, 0x00 }, req);
    }

    [Fact]
    public async Task ListExportedDevicesAsync_EmptyReply_ReturnsEmptyList()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            var req = new byte[8];
            Assert.True(await UsbipWireGuard.ReadExactAsync(stream, req));
            Assert.Equal(new byte[] { 0x01, 0x11, 0x80, 0x05, 0x00, 0x00, 0x00, 0x00 }, req);

            var reply = BuildDevlistReply(0, 0);
            await stream.WriteAsync(reply);
            await stream.FlushAsync();
        });

        var result = await UsbipProtocolClient.ListExportedDevicesAsync("127.0.0.1", port, timeoutMs: 3000);
        await serverTask;
        Assert.Empty(result);
    }

    [Fact]
    public async Task ReadDevlistReplyAsync_FragmentedMultiDevice_DecodesAllFields()
    {
        var rec1 = BuildDevlistDeviceRecord("1-2", 0x046D, 0xC52B, 0x1203, 0x00, 0x03, 0x03);
        var rec2 = BuildDevlistDeviceRecord("3-1.4", 0x1234, 0x5678, 0x0100, 0xEF, 0x0E, 0x01);
        var payload = BuildDevlistReply(0, 2, rec1, rec2);

        using var fragmented = new ChunkedReadStream(payload, chunkSize: 3);
        var devices = await UsbipProtocolClient.ReadDevlistReplyAsync(
            fragmented,
            "198.51.100.10",
            new StubUsbIdsService(new Dictionary<string, string> { ["046d:c52b"] = "Logitech Unifying Receiver" }));

        Assert.Equal(2, devices.Count);

        Assert.Equal("1-2", devices[0].BusId);
        Assert.Equal("046d:c52b", devices[0].HardwareId);
        Assert.Equal("1203", devices[0].Revision);
        Assert.Equal("Logitech Unifying Receiver", devices[0].Description);
        Assert.Equal("198.51.100.10", devices[0].ServerIP);

        Assert.Equal("3-1.4", devices[1].BusId);
        Assert.Equal("1234:5678", devices[1].HardwareId);
        Assert.Equal("0100", devices[1].Revision);
        Assert.Equal("USB Video / Camera Device", devices[1].Description);
    }

    [Theory]
    [InlineData(0x0110, 0x0005, 0u, 0u)]
    [InlineData(0x0111, 0x0003, 0u, 0u)]
    [InlineData(0x0111, 0x0005, 1u, 1u)]
    [InlineData(0x0111, 0x0005, 0u, 129u)]
    public async Task ReadDevlistReplyAsync_MalformedHeaders_FailClosed(ushort ver, ushort op, uint status, uint count)
    {
        var header = new byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0, 2), ver);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2, 2), op);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), status);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), count);

        using var ms = new MemoryStream(header);
        var devices = await UsbipProtocolClient.ReadDevlistReplyAsync(ms, "127.0.0.1");
        Assert.Empty(devices);
    }

    [Fact]
    public async Task ReadDevlistReplyAsync_OversizedInterfaceCount_FailsClosed()
    {
        var rec = new byte[UsbipProtocolClient.ExportedDeviceStructSize];
        Encoding.ASCII.GetBytes("1-1").CopyTo(rec, 256);
        rec[311] = 33; // > MaxInterfacesPerDevice (32)
        var payload = BuildDevlistReply(0, 1, rec);

        using var ms = new MemoryStream(payload);
        var devices = await UsbipProtocolClient.ReadDevlistReplyAsync(ms, "127.0.0.1");
        Assert.Empty(devices);
    }

    [Fact]
    public async Task ReadDevlistReplyAsync_InvalidBusId_Skipped()
    {
        var bad = BuildDevlistDeviceRecord("../evil", 0x1111, 0x2222, 0x0100, 0x03, 0x03);
        var good = BuildDevlistDeviceRecord("2-4", 0x0bda, 0x8153, 0x3000, 0x00, 0xFF);
        var payload = BuildDevlistReply(0, 2, bad, good);

        using var ms = new MemoryStream(payload);
        var devices = await UsbipProtocolClient.ReadDevlistReplyAsync(ms, "127.0.0.1");
        Assert.Single(devices);
        Assert.Equal("2-4", devices[0].BusId);
    }

    private sealed class StubUsbIdsService : IUsbIdsService
    {
        private readonly Dictionary<string, string> _map;
        public StubUsbIdsService(Dictionary<string, string> map) => _map = map;
        public bool IsLoaded => true;
        public Task LoadFromFileAsync(string filePath) => Task.CompletedTask;
        public string GetVendor(string vendorId) => "Unknown";
        public string GetProduct(string vendorId, string productId) => "Unknown";
        public string GetDeviceName(string vendorId, string productId) => GetDeviceDescription(vendorId, productId);
        public string GetVendorName(string vendorId) => "Unknown";
        public string GetDeviceDescription(string vendorId, string productId) =>
            _map.TryGetValue($"{vendorId}:{productId}".ToLowerInvariant(), out var name) ? name : "Unknown Device";
        public string? GetCustomName(string vendorId, string productId) => null;
        public void SetCustomName(string vendorId, string productId, string name) { }
        public void LoadCustomNames(Dictionary<string, string>? names) { }
    }

    private sealed class ChunkedReadStream : Stream
    {
        private readonly byte[] _data;
        private readonly int _chunkSize;
        private int _pos;

        public ChunkedReadStream(byte[] data, int chunkSize)
        {
            _data = data;
            _chunkSize = chunkSize;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= _data.Length) return 0;
            int n = Math.Min(Math.Min(count, _chunkSize), _data.Length - _pos);
            Array.Copy(_data, _pos, buffer, offset, n);
            _pos += n;
            return n;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_pos >= _data.Length) return ValueTask.FromResult(0);
            int n = Math.Min(Math.Min(buffer.Length, _chunkSize), _data.Length - _pos);
            _data.AsMemory(_pos, n).CopyTo(buffer);
            _pos += n;
            return ValueTask.FromResult(n);
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
