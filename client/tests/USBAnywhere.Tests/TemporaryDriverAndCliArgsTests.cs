using System;
using System.IO;
using USBAnywhere.Models;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class TemporaryDriverAndCliArgsTests
{
    [Theory]
    [InlineData(true, "FALTANTE", true)]
    [InlineData(true, " faltante ", true)]
    [InlineData(true, "NO_INSTANCIADO", false)]
    [InlineData(true, "INSTALADO", false)]
    [InlineData(true, null, false)]
    [InlineData(true, "", false)]
    [InlineData(false, "FALTANTE", false)]
    public void ShouldInstallOnStartup_OnlyWhenEnabledAndMissing(bool mode, string? status, bool expected)
    {
        Assert.Equal(expected, TemporaryDriverPolicy.ShouldInstallOnStartup(mode, status));
    }

    [Theory]
    [InlineData(true, true, "INSTALADO", true)]
    [InlineData(true, true, "NO_INSTANCIADO", true)]
    [InlineData(true, true, "FALTANTE", false)]
    [InlineData(true, false, "INSTALADO", false)]
    [InlineData(false, true, "INSTALADO", false)]
    [InlineData(true, true, null, false)]
    public void ShouldRecoverOwnershipOnStartup_RespectsFlagAndStatus(bool mode, bool owned, string? status, bool expected)
    {
        Assert.Equal(expected, TemporaryDriverPolicy.ShouldRecoverOwnershipOnStartup(mode, owned, status));
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, false)]
    public void ShouldUninstallOnExit_RequiresModeOwnershipAndCleanDetach(bool mode, bool owned, bool detached, bool expected)
    {
        Assert.Equal(expected, TemporaryDriverPolicy.ShouldUninstallOnExit(mode, owned, detached));
    }

    [Fact]
    public void ConfigService_RoundTripsTemporaryDriverFlags()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "usbanywhere_tempdrv_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var svc = new ConfigService(new TestEnvService(tempDir), new TestLoggerService());
            var cfg = svc.Load();
            Assert.False(cfg.TemporaryDriverMode);
            Assert.False(cfg.TemporaryDriverOwnedByApp);

            cfg.TemporaryDriverMode = true;
            cfg.TemporaryDriverOwnedByApp = true;
            svc.Save(cfg);

            var reloaded = svc.Load();
            Assert.True(reloaded.TemporaryDriverMode);
            Assert.True(reloaded.TemporaryDriverOwnedByApp);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void BuildAttachCliArgs_DefaultPort_OmitsTcpPortAndShortP()
    {
        var args = UsbipService.BuildAttachCliArgs("198.51.100.10", "3240", "1-2", attachOnce: true, serial: null, effectiveMode: "low-latency");

        Assert.DoesNotContain("--tcp-port", args);
        Assert.DoesNotContain("-p", args);
        Assert.Equal(new[] { "attach", "-r", "198.51.100.10", "-b", "1-2", "--once", "--receive-mode=low-latency" }, args);
    }

    [Fact]
    public void BuildAttachCliArgs_CustomPort_PlacesTcpPortBeforeAttachSubcommand()
    {
        var args = UsbipService.BuildAttachCliArgs("127.0.0.1", "8000", "3-1.2", attachOnce: true, serial: "SIM01", effectiveMode: "zero-copy");

        Assert.DoesNotContain("-p", args);
        Assert.Equal(new[] { "--tcp-port", "8000", "attach", "-r", "127.0.0.1", "-b", "3-1.2", "--once", "--serial", "SIM01", "--receive-mode=zero-copy" }, args);
    }

    private sealed class TestEnvService : Services.Interfaces.IEnvironmentService
    {
        public TestEnvService(string root)
        {
            AppDataPath = root;
            LogsPath = Path.Combine(root, "logs");
            BinPath = root;
            DriversPath = Path.Combine(root, "drivers");
            TempPath = root;
        }

        public string AppDataPath { get; }
        public string LogsPath { get; }
        public string BinPath { get; }
        public string DriversPath { get; }
        public string TempPath { get; }
        public bool IsPortableMode => true;
        public bool IsPortable => true;
        public string GetConfigFilePath() => Path.Combine(AppDataPath, "config.json");
        public void Initialize() { }
    }

    private sealed class TestLoggerService : Services.Interfaces.ILoggerService
    {
        public void Initialize() { }
        public void Info(string message) { }
        public void Warning(string message) { }
        public void Error(string message, Exception? ex = null) { }
        public void Debug(string message) { }
    }
}
