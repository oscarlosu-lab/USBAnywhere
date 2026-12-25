using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using USBAnywhere.Linux.Services;
using Xunit;

namespace USBAnywhere.Linux.Tests;

public class LinuxCustomPortTests
{
    [Fact]
    public void ParseAttachedPortsOutput_PreservesCustomPortAndIpv6()
    {
        var sample = """
            Port 00: <Port in Use> at High Speed(480Mbps)
                   unknown vendor : unknown product (1a86:7523)
                   0-0 -> usbip://198.51.100.12:8000/1-2
            Port 01: <Port in Use> at Full Speed(12Mbps)
                   unknown vendor : unknown product (045e:02fe)
                   0-1 -> usbip://[2001:db8::5]:9001/3-1.2
            Port 02: <Port in Use> at Full Speed(12Mbps)
                   unknown vendor : unknown product (046d:c52b)
                   0-2 -> usbip://203.0.113.4:3240/2-1
            """;

        var list = LinuxControlClient.ParseAttachedPortsOutput(sample);
        Assert.Equal(3, list.Count);
        Assert.Equal("198.51.100.12:8000", list[0].ServerIP);
        Assert.Equal("[2001:db8::5]:9001", list[1].ServerIP);
        Assert.Equal("203.0.113.4", list[2].ServerIP);
    }

    [Fact]
    public async Task AttachAsync_AcceptsHostPortAndRejectsInvalidPort()
    {
        var runner = new RecordingRunner();
        var client = new LinuxControlClient(runner, ctlPath: "usbanywhere-ctl", isRootProvider: () => true);

        var ok = await client.AttachAsync("198.51.100.15:8000", "1-2");
        Assert.True(ok.Success);
        Assert.Equal(new[] { "connect", "198.51.100.15:8000", "1-2" }, runner.LastArgs);

        var bad = await client.AttachAsync("198.51.100.15:99999", "1-2");
        Assert.False(bad.Success);
    }

    [Fact]
    public async Task QueryRemoteDevicesAsync_PassesTcpPortBeforeListSubcommand()
    {
        var runner = new RecordingRunner(stdout: "  1-2 : CH340 (1a86:7523)\n");
        var client = new LinuxControlClient(runner, ctlPath: "usbanywhere-ctl", isRootProvider: () => true);

        var devs = await client.QueryRemoteDevicesAsync("203.0.113.99:8000");
        Assert.Single(devs);
        Assert.Equal("203.0.113.99:8000", devs[0].ServerIP);
        Assert.Equal(new[] { "--tcp-port", "8000", "list", "-r", "203.0.113.99" }, runner.LastArgs);
    }

    private sealed class RecordingRunner : ILinuxCommandRunner
    {
        private readonly string _stdout;
        public List<string> LastArgs { get; private set; } = new();

        public RecordingRunner(string stdout = "")
        {
            _stdout = stdout;
        }

        public Task<CommandExecutionResult> RunAsync(string fileName, IReadOnlyList<string> args, int timeoutMs = 15000, CancellationToken ct = default)
        {
            LastArgs = new List<string>(args);
            return Task.FromResult(new CommandExecutionResult(0, _stdout, string.Empty, false));
        }
    }
}
