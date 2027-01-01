using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

public class SecureMutualTlsTests
{
    private sealed class MemoryConfigService : IConfigService
    {
        public AppConfig Current { get; set; } = new();
        public AppConfig Load() => Current;
        public void Save(AppConfig config) => Current = config;
        public void SetLanguage(string language) => Current.Language = language;
    }

    private sealed class FakeEnvService : IEnvironmentService
    {
        public string AppDataPath => AppContext.BaseDirectory;
        public string LogsPath => AppContext.BaseDirectory;
        public string BinPath => AppContext.BaseDirectory;
        public string DriversPath => AppContext.BaseDirectory;
        public string TempPath => AppContext.BaseDirectory;
        public string GetConfigFilePath() => "memory://config.json";
        public void Initialize() { }
        public bool IsPortableMode => false;
        public bool IsPortable => false;
    }

    private sealed class FakeDriverService : IDriverService
    {
        public string GetDriverStatus() => "OK";
        public Task<bool> IsDriverInstalledAsync() => Task.FromResult(true);
        public Task<bool> InstallDriverAsync() => Task.FromResult(true);
        public Task<bool> UninstallDriverAsync() => Task.FromResult(true);
    }

    private static X509Certificate2 MakeLeaf(string cn, string ekuOid, DateTimeOffset? from = null, DateTimeOffset? to = null)
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var raw = SecureClientIdentity.IssueSelfSignedLeaf(
            ec,
            cn,
            ekuOid,
            from ?? DateTimeOffset.UtcNow.AddMinutes(-5),
            to ?? DateTimeOffset.UtcNow.AddHours(1));
        return X509CertificateLoader.LoadPkcs12(
            raw.Export(X509ContentType.Pfx, "test"),
            "test",
            X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
    }

    [Fact]
    public void FingerprintNormalizeAndFormat_RoundTrips()
    {
        var raw = string.Concat(Enumerable.Repeat("0A1b2C3d", 8));
        var norm = SecureClientIdentity.NormalizeFingerprint(string.Join(":", Enumerable.Range(0, 16).Select(i => raw.Substring(i * 4, 4))));
        Assert.NotNull(norm);
        Assert.Equal(raw.ToLowerInvariant(), norm);
        Assert.Null(SecureClientIdentity.NormalizeFingerprint("abcd"));
        Assert.Null(SecureClientIdentity.NormalizeFingerprint(new string('g', 64)));
        Assert.Equal(16 + 15, SecureClientIdentity.FormatFingerprint(norm!).Count(c => c == ' ') + 16);
    }

    [Fact]
    public void VerifyPeerLeafCertificate_ValidatesPinEkuAndExpiry()
    {
        using var serverCert = MakeLeaf("USBAnywhere Test Phone", SecureClientIdentity.ServerAuthOid);
        string pin = SecureClientIdentity.ComputeFingerprint(serverCert);

        Assert.True(SecureClientIdentity.VerifyPeerLeafCertificate(serverCert, pin, SecureClientIdentity.ServerAuthOid));
        Assert.False(SecureClientIdentity.VerifyPeerLeafCertificate(serverCert, pin, SecureClientIdentity.ClientAuthOid));
        Assert.False(SecureClientIdentity.VerifyPeerLeafCertificate(serverCert, new string('f', 64), SecureClientIdentity.ServerAuthOid));
        Assert.False(SecureClientIdentity.VerifyPeerLeafCertificate(serverCert, pin, SecureClientIdentity.ServerAuthOid, DateTimeOffset.UtcNow.AddHours(2)));
    }

    [Fact]
    public async Task LoopbackMutualTls_SucceedsForPinnedAndClassifiesTrustVsTransient()
    {
        using var serverCert = MakeLeaf("USBAnywhere Test Server", SecureClientIdentity.ServerAuthOid);
        using var clientCert = MakeLeaf("USBAnywhere Test PC", SecureClientIdentity.ClientAuthOid);
        string serverPin = SecureClientIdentity.ComputeFingerprint(serverCert);
        string clientPin = SecureClientIdentity.ComputeFingerprint(clientCert);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int tlsPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        string serverErr = "";
        var serverTask = Task.Run(async () =>
        {
            while (!cts.Token.IsCancellationRequested)
            {
                TcpClient? tcp = null;
                try
                {
                    tcp = await listener.AcceptTcpClientAsync(cts.Token);
                    using var _ = tcp;
                    using var ssl = new SslStream(
                        tcp.GetStream(),
                        false,
                        (_, cert, _, _) => SecureClientIdentity.VerifyPeerLeafCertificate(
                            cert as X509Certificate2, clientPin, SecureClientIdentity.ClientAuthOid));
                    await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                    {
                        ServerCertificate = serverCert,
                        ClientCertificateRequired = true,
                        EnabledSslProtocols = SecureClientIdentity.PreferredClientProtocols,
                        CertificateRevocationCheckMode = X509RevocationMode.NoCheck
                    }, cts.Token);
                    byte[] ping = new byte[4];
                    await ssl.ReadExactlyAsync(ping, cts.Token);
                    await ssl.WriteAsync(ping, cts.Token);
                }
                catch (Exception ex) { serverErr = $"{ex.GetType().Name}: {ex.Message}"; break; }
            }
        }, cts.Token);

        try
        {
            using var goodBridge = new TlsTunnelBridge(
                "127.0.0.1", tlsPort, serverPin, requireMutualTls: true,
                clientCertificateProvider: () => X509CertificateLoader.LoadPkcs12(
                    clientCert.Export(X509ContentType.Pfx, "t"),
                    "t",
                    X509KeyStorageFlags.UserKeySet));
            int localPort = goodBridge.Start();

            using (var c = new TcpClient())
            {
                await c.ConnectAsync("127.0.0.1", localPort, cts.Token);
                var st = c.GetStream();
                await st.WriteAsync(new byte[] { 1, 2, 3, 4 }, cts.Token);
                byte[] echo = new byte[4];
                try
                {
                    await st.ReadExactlyAsync(echo, cts.Token);
                }
                catch (Exception ex)
                {
                    Assert.Fail($"Loopback failed: {ex.Message} | bridge={goodBridge.LastFailureKind}:{goodBridge.LastFailureMessage} | srv={serverErr}");
                }
                Assert.Equal(new byte[] { 1, 2, 3, 4 }, echo);
                Assert.Equal(TlsFailureKind.None, goodBridge.LastFailureKind);
            }

            // Wrong server pin must classify as TrustFailure.
            var badPinResult = await TlsTunnelBridge.TestMutualTlsAsync(
                "127.0.0.1", tlsPort, new string('e', 64), clientCert, cts.Token);
            Assert.False(badPinResult.Success);
            Assert.Equal(TlsFailureKind.TrustFailure, badPinResult.FailureKind);

            // Closed port must classify as TransientNetwork (never TrustFailure).
            listener.Stop();
            var downResult = await TlsTunnelBridge.TestMutualTlsAsync(
                "127.0.0.1", tlsPort, serverPin, clientCert, cts.Token);
            Assert.False(downResult.Success);
            Assert.Equal(TlsFailureKind.TransientNetwork, downResult.FailureKind);
        }
        finally
        {
            cts.Cancel();
            listener.Stop();
            try { await serverTask; } catch { }
        }
    }

    [Fact]
    public async Task PerServerRouting_DoesNotBlockUnpairedServersAndForgetCleansOnlyTarget()
    {
        var cfg = new MemoryConfigService
        {
            Current = new AppConfig
            {
                PairedServers = new List<PairedServerEntry>
                {
                    new()
                    {
                        Host = "192.0.2.10",
                        ServerName = "Phone",
                        TlsPort = 3243,
                        TlsFingerprint = new string('a', 64),
                        UseTls = true,
                        UseMutualTls = true
                    },
                    new()
                    {
                        Host = "192.0.2.20",
                        ServerName = "Pi",
                        UsbipPort = 3240,
                        UseTls = false,
                        UseMutualTls = false
                    }
                }
            }
        };

        var svc = new UsbipService(NullLogger<UsbipService>.Instance, new FakeEnvService(), new FakeDriverService(), configService: cfg);

        var phoneEndpoint = svc.ResolveAttachEndpoint("192.0.2.10");
        Assert.True(phoneEndpoint.UsingTls);
        Assert.Equal("127.0.0.1", phoneEndpoint.Host);

        var piEndpoint = svc.ResolveAttachEndpoint("192.0.2.20");
        Assert.False(piEndpoint.UsingTls);
        Assert.Equal("192.0.2.20", piEndpoint.Host);
        Assert.Equal("3240", piEndpoint.Port);

        var otherEndpoint = svc.ResolveAttachEndpoint("192.0.2.99");
        Assert.False(otherEndpoint.UsingTls);
        Assert.Equal("192.0.2.99", otherEndpoint.Host);

        bool forgotten = await svc.ForgetPairedServerAsync("192.0.2.10");
        Assert.True(forgotten);
        Assert.Single(cfg.Current.PairedServers);
        Assert.Equal("192.0.2.20", cfg.Current.PairedServers[0].Host);

        var afterForget = svc.ResolveAttachEndpoint("192.0.2.10");
        Assert.False(afterForget.UsingTls);
    }

    [Fact]
    public async Task WindowsCngNonExportableIdentity_CompletesRealLoopbackMutualTls()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string tempDir = Path.Combine(Path.GetTempPath(), "ua_cng_test_" + Guid.NewGuid().ToString("N"));
        string keyName = "USBAnywhere.TestCng." + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(tempDir);

        using var serverCert = MakeLeaf("USBAnywhere CNG Loopback Server", SecureClientIdentity.ServerAuthOid);
        string serverPin = SecureClientIdentity.ComputeFingerprint(serverCert);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int tlsPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        try
        {
            using var clientCert = SecureClientIdentity.GetOrCreateIdentity(tempDir, keyName);
            string clientPin = SecureClientIdentity.ComputeFingerprint(clientCert);

            var serverTask = Task.Run(async () =>
            {
                using var tcp = await listener.AcceptTcpClientAsync(cts.Token);
                using var ssl = new SslStream(
                    tcp.GetStream(),
                    false,
                    (_, cert, _, _) => SecureClientIdentity.VerifyPeerLeafCertificate(
                        cert as X509Certificate2, clientPin, SecureClientIdentity.ClientAuthOid));
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = serverCert,
                    ClientCertificateRequired = true,
                    EnabledSslProtocols = SecureClientIdentity.PreferredClientProtocols,
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck
                }, cts.Token);

                byte[] req = new byte[8];
                await ssl.ReadExactlyAsync(req, cts.Token);
                // OP_REP_DEVLIST: version 0x0111, opcode 0x0005, status 0, count 0
                byte[] rep = { 0x01, 0x11, 0x00, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
                await ssl.WriteAsync(rep, cts.Token);
                await ssl.FlushAsync(cts.Token);
            }, cts.Token);

            var result = await TlsTunnelBridge.TestMutualTlsAsync("127.0.0.1", tlsPort, serverPin, clientCert, cts.Token);
            await serverTask;

            Assert.True(result.Success, $"CNG mTLS test failed: {result.FailureKind} - {result.Message}");
            Assert.Equal(TlsFailureKind.None, result.FailureKind);
            Assert.Equal(0, result.DeviceCount);
        }
        finally
        {
            cts.Cancel();
            listener.Stop();
            try
            {
                if (CngKey.Exists(keyName))
                {
                    using var k = CngKey.Open(keyName);
                    k.Delete();
                }
            }
            catch { }
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void StoredOwnLeaf_NotSilentlyRotated_OnClockSkewOrExpiry()
    {
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        using var otherKey = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        using var futureCert = SecureClientIdentity.IssueSelfSignedLeaf(
            key, "Clock Skew PC", SecureClientIdentity.ClientAuthOid,
            DateTimeOffset.UtcNow.AddDays(30), DateTimeOffset.UtcNow.AddYears(1));
        using var expiredCert = SecureClientIdentity.IssueSelfSignedLeaf(
            key, "Expired PC", SecureClientIdentity.ClientAuthOid,
            DateTimeOffset.UtcNow.AddYears(-2), DateTimeOffset.UtcNow.AddDays(-1));

        Assert.True(SecureClientIdentity.VerifyStoredOwnLeaf(futureCert, key));
        Assert.True(SecureClientIdentity.VerifyStoredOwnLeaf(expiredCert, key));
        Assert.False(SecureClientIdentity.VerifyStoredOwnLeaf(futureCert, otherKey));
    }

    [Fact]
    public void PairedSnakeUsbipIdentity_IsKept_AndRotationReplacesIt()
    {
        if (!OperatingSystem.IsWindows()) return;

        string root = Path.Combine(Path.GetTempPath(), "ua_adopt_test_" + Guid.NewGuid().ToString("N"));
        string legacyDir = Path.Combine(root, "old");
        string dir = Path.Combine(root, "new");
        string legacyKey = "USBAnywhere.TestCng." + Guid.NewGuid().ToString("N");
        string key = "USBAnywhere.TestCng." + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(dir);

        try
        {
            Assert.Null(SecureClientIdentity.TryAdoptLegacyIdentity(dir, key, legacyDir, legacyKey));

            string paired = SecureClientIdentity.GetFingerprint(legacyDir, legacyKey);
            using (var first = SecureClientIdentity.TryAdoptLegacyIdentity(dir, key, legacyDir, legacyKey))
            {
                Assert.NotNull(first);
                Assert.Equal(paired, SecureClientIdentity.ComputeFingerprint(first!));
                Assert.True(first!.HasPrivateKey);
            }

            // Still the same identity once SnakeUSBIP's own folder is gone.
            Directory.Delete(legacyDir, recursive: true);
            using (var second = SecureClientIdentity.TryAdoptLegacyIdentity(dir, key, legacyDir, legacyKey))
            {
                Assert.Equal(paired, SecureClientIdentity.ComputeFingerprint(second!));
            }

            using (var rotated = SecureClientIdentity.RotateIdentity(dir, key))
            {
                Assert.NotEqual(paired, SecureClientIdentity.ComputeFingerprint(rotated));
            }
            Assert.Null(SecureClientIdentity.TryAdoptLegacyIdentity(dir, key, legacyDir, legacyKey));
        }
        finally
        {
            foreach (var name in new[] { legacyKey, key })
            {
                if (!CngKey.Exists(name)) continue;
                using var k = CngKey.Open(name);
                k.Delete();
            }
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SnakeUsbipCertificateThatDoesNotMatchItsKey_IsNotKept()
    {
        if (!OperatingSystem.IsWindows()) return;

        string root = Path.Combine(Path.GetTempPath(), "ua_adopt_test_" + Guid.NewGuid().ToString("N"));
        string legacyDir = Path.Combine(root, "old");
        string dir = Path.Combine(root, "new");
        string legacyKey = "USBAnywhere.TestCng." + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(dir);

        try
        {
            SecureClientIdentity.GetFingerprint(legacyDir, legacyKey);
            using (var other = MakeLeaf("Other PC", SecureClientIdentity.ClientAuthOid))
                File.WriteAllBytes(Path.Combine(legacyDir, "secure_client.cer"), other.RawData);

            Assert.Null(SecureClientIdentity.TryAdoptLegacyIdentity(dir, legacyKey + ".new", legacyDir, legacyKey));
            Assert.False(File.Exists(Path.Combine(dir, "secure_client.cer")));
        }
        finally
        {
            if (CngKey.Exists(legacyKey))
            {
                using var k = CngKey.Open(legacyKey);
                k.Delete();
            }
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
