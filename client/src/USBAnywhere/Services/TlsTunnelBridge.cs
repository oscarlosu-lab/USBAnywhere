using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace USBAnywhere.Services;

public enum TlsFailureKind
{
    None = 0,
    TransientNetwork = 1,
    TrustFailure = 2
}

/// <summary>
/// Loopback TCP-to-TLS bridge allowing the native USB/IP kernel driver to attach over pinned TLS 1.2/1.3
/// or mutual TLS 1.3/1.2 (per-server, dual-stack IPv4/IPv6, resilient to transient Wi-Fi drops).
/// </summary>
public sealed class TlsTunnelBridge : IDisposable
{
    private readonly string _remoteHost;
    private readonly int _remoteTlsPort;
    private readonly string _expectedFingerprintSha256;
    private readonly bool _requireMutualTls;
    private readonly Func<X509Certificate2>? _clientCertificateProvider;
    private readonly SemaphoreSlim _connLimit = new(64, 64);
    private readonly ConcurrentDictionary<int, TcpClient> _activeClients = new();
    private int _nextClientId;
    private TcpListener? _localListener;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    public string RemoteHost => _remoteHost;
    public int RemoteTlsPort => _remoteTlsPort;
    public string ExpectedFingerprintSha256 => _expectedFingerprintSha256;
    public bool RequireMutualTls => _requireMutualTls;
    public int LocalPort => (_localListener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;

    public TlsFailureKind LastFailureKind { get; private set; } = TlsFailureKind.None;
    public string LastFailureMessage { get; private set; } = string.Empty;
    public event Action<TlsFailureKind, string>? FailureObserved;

    public TlsTunnelBridge(
        string remoteHost,
        int remoteTlsPort,
        string expectedFingerprintSha256,
        bool requireMutualTls = false,
        Func<X509Certificate2>? clientCertificateProvider = null)
    {
        _remoteHost = remoteHost;
        _remoteTlsPort = remoteTlsPort;
        _expectedFingerprintSha256 = (SecureClientIdentity.NormalizeFingerprint(expectedFingerprintSha256)
            ?? expectedFingerprintSha256.Trim().ToLowerInvariant());
        _requireMutualTls = requireMutualTls;
        _clientCertificateProvider = clientCertificateProvider;
    }

    public static bool VerifyCertificateFingerprint(byte[]? certSha256Hash, string expectedHex)
    {
        if (certSha256Hash == null || string.IsNullOrWhiteSpace(expectedHex)) return false;
        var actualHex = Convert.ToHexString(certSha256Hash).ToLowerInvariant();
        var cleanExpected = expectedHex.Trim().ToLowerInvariant();
        if (actualHex.Length != cleanExpected.Length) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actualHex),
            Encoding.ASCII.GetBytes(cleanExpected));
    }

    public bool MatchesConfig(int remoteTlsPort, string expectedFingerprintSha256, bool requireMutualTls)
    {
        var norm = SecureClientIdentity.NormalizeFingerprint(expectedFingerprintSha256)
            ?? expectedFingerprintSha256.Trim().ToLowerInvariant();
        return _remoteTlsPort == remoteTlsPort &&
               _requireMutualTls == requireMutualTls &&
               string.Equals(_expectedFingerprintSha256, norm, StringComparison.OrdinalIgnoreCase);
    }

    public int Start()
    {
        if (_cts != null) return LocalPort;
        _cts = new CancellationTokenSource();
        _localListener = new TcpListener(IPAddress.Loopback, 0);
        _localListener.Start();
        _ = Task.Run(() => AcceptLoopAsync(_cts.Token), _cts.Token);
        return LocalPort;
    }

    private void RecordFailure(TlsFailureKind kind, string message)
    {
        LastFailureKind = kind;
        LastFailureMessage = message;
        try { FailureObserved?.Invoke(kind, message); } catch { }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _localListener != null)
        {
            try
            {
                var localClient = await _localListener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                int id = Interlocked.Increment(ref _nextClientId);
                _activeClients[id] = localClient;
                _ = Task.Run(() => PumpConnectionAsync(id, localClient, ct), ct);
            }
            catch (OperationCanceledException) { break; }
            catch { if (ct.IsCancellationRequested) break; }
        }
    }

    internal static void ConfigureTunnelSocket(Socket socket)
    {
        socket.NoDelay = true;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 20);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (SocketException) { }
        catch (PlatformNotSupportedException) { }
    }

    internal static void ConfigureTunnelSocket(TcpClient client) => ConfigureTunnelSocket(client.Client);

    public static async Task<(bool Success, TlsFailureKind FailureKind, string Protocol, int DeviceCount, string Message)> TestMutualTlsAsync(
        string host,
        int tlsPort,
        string expectedServerPin,
        X509Certificate2 clientCert,
        CancellationToken ct = default)
    {
        var normPin = SecureClientIdentity.NormalizeFingerprint(expectedServerPin);
        if (normPin == null)
            return (false, TlsFailureKind.TrustFailure, "", 0, "Invalid SHA-256 fingerprint (64 hex digits required).");

        using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            ConfigureTunnelSocket(socket);
            using var hsCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            hsCts.CancelAfter(10000);
            await socket.ConnectAsync(host, tlsPort, hsCts.Token).ConfigureAwait(false);

            using var ssl = new SslStream(
                new NetworkStream(socket, ownsSocket: false),
                leaveInnerStreamOpen: false,
                (_, cert, _, _) => SecureClientIdentity.VerifyPeerLeafCertificate(
                    cert as X509Certificate2, normPin, SecureClientIdentity.ServerAuthOid));

            ssl.ReadTimeout = 10000;
            ssl.WriteTimeout = 10000;
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = host,
                EnabledSslProtocols = SecureClientIdentity.PreferredClientProtocols,
                AllowTlsResume = false,
                AllowRenegotiation = false,
                ClientCertificates = new X509CertificateCollection { clientCert },
                LocalCertificateSelectionCallback = (_, _, _, _, _) => clientCert,
                CertificateChainPolicy = new X509ChainPolicy
                {
                    DisableCertificateDownloads = true,
                    RevocationMode = X509RevocationMode.NoCheck
                }
            }, hsCts.Token).ConfigureAwait(false);

            if (!ssl.IsMutuallyAuthenticated)
                return (false, TlsFailureKind.TrustFailure, ssl.SslProtocol.ToString(), 0, "Server did not complete mutual TLS authentication.");

            // Send OP_REQ_DEVLIST (0x0111, 0x8005, 0) to confirm end-to-end USB/IP framing.
            byte[] req = { 0x01, 0x11, 0x80, 0x05, 0x00, 0x00, 0x00, 0x00 };
            await ssl.WriteAsync(req, hsCts.Token).ConfigureAwait(false);
            await ssl.FlushAsync(hsCts.Token).ConfigureAwait(false);

            byte[] hdr = new byte[12];
            await ReadExactlyAsync(ssl, hdr, hsCts.Token).ConfigureAwait(false);
            int version = (hdr[0] << 8) | hdr[1];
            int opCode = (hdr[2] << 8) | hdr[3];
            int status = (hdr[4] << 24) | (hdr[5] << 16) | (hdr[6] << 8) | hdr[7];
            int devCount = (hdr[8] << 24) | (hdr[9] << 16) | (hdr[10] << 8) | hdr[11];
            if (version != 0x0111 || opCode != 0x0005 || status != 0 || devCount < 0)
                return (false, TlsFailureKind.TrustFailure, ssl.SslProtocol.ToString(), 0, "Unexpected USB/IP response over mTLS.");

            return (true, TlsFailureKind.None, ssl.SslProtocol.ToString(), devCount, $"{ssl.SslProtocol} OK ({devCount} device(s))");
        }
        catch (Exception ex) when (IsTlsAlertOrAuthError(ex))
        {
            return (false, TlsFailureKind.TrustFailure, "", 0, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
        {
            return (false, TlsFailureKind.TransientNetwork, "", 0, ex.Message);
        }
    }

    private static bool IsTlsAlertOrAuthError(Exception ex)
    {
        for (Exception? cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is AuthenticationException)
                return true;
            if (cur is System.ComponentModel.Win32Exception w32 &&
                w32.NativeErrorCode is unchecked((int)0x80090330)
                                    or unchecked((int)0x80090326)
                                    or unchecked((int)0x80090325))
            {
                return true;
            }
        }
        return false;
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct).ConfigureAwait(false);
            if (n <= 0) throw new EndOfStreamException("Unexpected EOF during TLS probe.");
            offset += n;
        }
    }

    private async Task PumpConnectionAsync(int clientId, TcpClient localClient, CancellationToken ct)
    {
        bool acquired = false;
        X509Certificate2? ownedClientCert = null;
        using (localClient)
        {
            try
            {
                acquired = await _connLimit.WaitAsync(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
                if (!acquired) return;

                ConfigureTunnelSocket(localClient);
                using var remoteSocket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                ConfigureTunnelSocket(remoteSocket);

                using var hsCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                hsCts.CancelAfter(10000);
                await remoteSocket.ConnectAsync(_remoteHost, _remoteTlsPort, hsCts.Token).ConfigureAwait(false);

                using var remoteStream = new NetworkStream(remoteSocket, ownsSocket: false);
                using var ssl = new SslStream(
                    remoteStream,
                    leaveInnerStreamOpen: false,
                    (_, cert, _, _) =>
                    {
                        if (cert == null) return false;
                        return _requireMutualTls
                            ? SecureClientIdentity.VerifyPeerLeafCertificate(
                                cert as X509Certificate2,
                                _expectedFingerprintSha256,
                                SecureClientIdentity.ServerAuthOid)
                            : VerifyCertificateFingerprint(
                                cert.GetCertHash(HashAlgorithmName.SHA256),
                                _expectedFingerprintSha256);
                    });

                ssl.ReadTimeout = 10000;
                ssl.WriteTimeout = 10000;

                var authOpts = new SslClientAuthenticationOptions
                {
                    TargetHost = _remoteHost,
                    EnabledSslProtocols = _requireMutualTls
                        ? SecureClientIdentity.PreferredClientProtocols
                        : (SslProtocols.Tls12 | SslProtocols.Tls13),
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                    AllowRenegotiation = false,
                    AllowTlsResume = !_requireMutualTls
                };

                if (_requireMutualTls)
                {
                    ownedClientCert = (_clientCertificateProvider ?? (() => SecureClientIdentity.GetOrCreateIdentity()))();
                    authOpts.ClientCertificates = new X509CertificateCollection { ownedClientCert };
                    authOpts.LocalCertificateSelectionCallback = (_, _, _, _, _) => ownedClientCert;
                    authOpts.CertificateChainPolicy = new X509ChainPolicy
                    {
                        DisableCertificateDownloads = true,
                        RevocationMode = X509RevocationMode.NoCheck
                    };
                }

                await ssl.AuthenticateAsClientAsync(authOpts, hsCts.Token).ConfigureAwait(false);
                if (_requireMutualTls && !ssl.IsMutuallyAuthenticated)
                {
                    throw new AuthenticationException("Mutual TLS authentication was not completed by peer.");
                }

                LastFailureKind = TlsFailureKind.None;
                LastFailureMessage = string.Empty;

                ssl.ReadTimeout = Timeout.Infinite;
                ssl.WriteTimeout = Timeout.Infinite;

                using var localStream = localClient.GetStream();
                using var pumpCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var t1 = localStream.CopyToAsync(ssl, 65536, pumpCts.Token);
                var t2 = ssl.CopyToAsync(localStream, 65536, pumpCts.Token);
                await Task.WhenAny(t1, t2).ConfigureAwait(false);
                pumpCts.Cancel();
                try { await Task.WhenAll(t1, t2).ConfigureAwait(false); } catch { }
            }
            catch (ObjectDisposedException) when (_disposed || ct.IsCancellationRequested)
            {
                // Bridge disposed while connection task was shutting down.
            }
            catch (Exception ex) when (IsTlsAlertOrAuthError(ex))
            {
                RecordFailure(TlsFailureKind.TrustFailure, ex.Message);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
            {
                if (!ct.IsCancellationRequested)
                {
                    RecordFailure(TlsFailureKind.TransientNetwork, ex.Message);
                }
            }
            catch (Exception ex)
            {
                RecordFailure(TlsFailureKind.TrustFailure, $"{ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                _activeClients.TryRemove(clientId, out _);
                ownedClientCert?.Dispose();
                if (acquired) _connLimit.Release();
            }
        }
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _localListener?.Stop(); } catch { }
        _localListener = null;
        foreach (var kv in _activeClients)
        {
            if (_activeClients.TryRemove(kv.Key, out var c))
            {
                try { c.Dispose(); } catch { }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _cts?.Dispose();
        _cts = null;
        _connLimit.Dispose();
    }
}
