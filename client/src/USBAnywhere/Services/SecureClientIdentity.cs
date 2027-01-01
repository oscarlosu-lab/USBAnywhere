using System.IO;
using System.Runtime.Versioning;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace USBAnywhere.Services;

/// <summary>
/// Manages the Windows client's non-exportable ECDSA P-256 CNG identity and strict
/// self-signed leaf certificate verification for per-server mutual TLS pairing.
/// Supports mTLS 1.3 on Windows 11/Server 2022+ (build 20348+) and mTLS 1.2 on Windows 10.
/// </summary>
public static class SecureClientIdentity
{
    public const string ClientAuthOid = "1.3.6.1.5.5.7.3.2";
    public const string ServerAuthOid = "1.3.6.1.5.5.7.3.1";
    private const string EcdsaWithSha256Oid = "1.2.840.10045.4.3.2";
    private const string NistP256Oid = "1.2.840.10045.3.1.7";
    private const string DefaultKeyName = "USBAnywhere.SecurePairing.Client.v1";
    private const string LegacyKeyName = "SnakeUSBIP.SecurePairing.Client.v1";
    private const string LeafFileName = "secure_client.cer";

    private static readonly object Sync = new();

    public static bool IsTls13Supported =>
        !OperatingSystem.IsWindows() || OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348);

    public static SslProtocols PreferredClientProtocols =>
        IsTls13Supported ? SslProtocols.Tls13 : SslProtocols.Tls12;

    public static string PreferredProtocolLabel =>
        IsTls13Supported ? "mTLS 1.3" : "mTLS 1.2";

    public static string DefaultStorageDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "USBAnywhere");

    private static string LegacyStorageDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnakeUSBIP");

    public static string? NormalizeFingerprint(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var sb = new StringBuilder(64);
        foreach (char ch in raw.Trim())
        {
            if (ch is ' ' or ':' or '-') continue;
            if (!Uri.IsHexDigit(ch)) return null;
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.Length == 64 ? sb.ToString() : null;
    }

    public static string FormatFingerprint(string hex)
    {
        var norm = NormalizeFingerprint(hex) ?? hex.Trim().ToLowerInvariant();
        if (norm.Length <= 4) return norm;
        var sb = new StringBuilder(norm.Length + norm.Length / 4);
        for (int i = 0; i < norm.Length; i++)
        {
            if (i > 0 && i % 4 == 0) sb.Append(' ');
            sb.Append(norm[i]);
        }
        return sb.ToString();
    }

    public static string ComputeFingerprint(X509Certificate2 cert) =>
        Convert.ToHexString(cert.GetCertHash(HashAlgorithmName.SHA256)).ToLowerInvariant();

    public static X509Certificate2 IssueSelfSignedLeaf(
        ECDsa key,
        string commonName,
        string ekuOid,
        DateTimeOffset notBefore,
        DateTimeOffset notAfter)
    {
        var req = new CertificateRequest($"CN={commonName}", key, HashAlgorithmName.SHA256);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(ekuOid) }, false));
        return req.CreateSelfSigned(notBefore, notAfter);
    }

    public static bool VerifyPeerLeafCertificate(
        X509Certificate2? cert,
        string? expectedPinHex,
        string requiredEkuOid,
        DateTimeOffset? nowUtc = null)
    {
        if (cert == null) return false;
        var expected = NormalizeFingerprint(expectedPinHex);
        if (expected == null) return false;

        byte[] actualHash = cert.GetCertHash(HashAlgorithmName.SHA256);
        byte[] expectedHash = Convert.FromHexString(expected);
        if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
            return false;

        var now = (nowUtc ?? DateTimeOffset.UtcNow).UtcDateTime;
        if (now < cert.NotBefore.ToUniversalTime() || now >= cert.NotAfter.ToUniversalTime())
            return false;

        if (!cert.SubjectName.RawData.AsSpan().SequenceEqual(cert.IssuerName.RawData))
            return false;

        if (!string.Equals(cert.SignatureAlgorithm.Value, EcdsaWithSha256Oid, StringComparison.Ordinal))
            return false;

        using var pub = cert.GetECDsaPublicKey();
        if (pub == null) return false;
        if (!string.Equals(pub.ExportParameters(false).Curve.Oid?.Value, NistP256Oid, StringComparison.Ordinal))
            return false;

        if (cert.Extensions.OfType<X509BasicConstraintsExtension>().Any(e => e.CertificateAuthority))
            return false;

        var ku = cert.Extensions.OfType<X509KeyUsageExtension>().SingleOrDefault();
        if (ku != null && !ku.KeyUsages.HasFlag(X509KeyUsageFlags.DigitalSignature))
            return false;

        var eku = cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().SingleOrDefault()?.EnhancedKeyUsages;
        if (eku == null || eku.Count != 1 || !string.Equals(eku[0].Value, requiredEkuOid, StringComparison.Ordinal))
            return false;

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(cert);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.VerificationTime = now;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(requiredEkuOid));
        return chain.Build(cert) && chain.ChainElements.Count == 1;
    }


    /// <summary>
    /// Verifies structural and public-key integrity of the PC's own stored leaf certificate
    /// WITHOUT checking wall-clock validity dates, preventing silent key rotation on clock skew or expiry.
    /// </summary>
    internal static bool VerifyStoredOwnLeaf(X509Certificate2? leaf, ECDsa? privateKey)
    {
        if (leaf == null || privateKey == null) return false;
        if (!leaf.SubjectName.RawData.AsSpan().SequenceEqual(leaf.IssuerName.RawData)) return false;
        if (!string.Equals(leaf.SignatureAlgorithm.Value, EcdsaWithSha256Oid, StringComparison.Ordinal)) return false;

        using var leafPub = leaf.GetECDsaPublicKey();
        if (leafPub == null) return false;
        var leafParams = leafPub.ExportParameters(false);
        var keyParams = privateKey.ExportParameters(false);
        if (!string.Equals(leafParams.Curve.Oid?.Value, NistP256Oid, StringComparison.Ordinal)) return false;
        if (!string.Equals(keyParams.Curve.Oid?.Value, NistP256Oid, StringComparison.Ordinal)) return false;
        if (leafParams.Q.X == null || leafParams.Q.Y == null || keyParams.Q.X == null || keyParams.Q.Y == null) return false;
        if (!CryptographicOperations.FixedTimeEquals(leafParams.Q.X, keyParams.Q.X)) return false;
        if (!CryptographicOperations.FixedTimeEquals(leafParams.Q.Y, keyParams.Q.Y)) return false;

        if (leaf.Extensions.OfType<X509BasicConstraintsExtension>().Any(e => e.CertificateAuthority)) return false;
        var ku = leaf.Extensions.OfType<X509KeyUsageExtension>().SingleOrDefault();
        if (ku != null && !ku.KeyUsages.HasFlag(X509KeyUsageFlags.DigitalSignature)) return false;
        var eku = leaf.Extensions.OfType<X509EnhancedKeyUsageExtension>().SingleOrDefault()?.EnhancedKeyUsages;
        if (eku == null || eku.Count != 1 || !string.Equals(eku[0].Value, ClientAuthOid, StringComparison.Ordinal)) return false;

        return true;
    }

    public static X509Certificate2 GetOrCreateIdentity(string? storageDir = null, string? keyName = null)
    {
        lock (Sync)
        {
            return OpenOrCreateInternal(
                storageDir ?? DefaultStorageDirectory,
                keyName ?? DefaultKeyName,
                forceRotate: false);
        }
    }

    public static string GetFingerprint(string? storageDir = null, string? keyName = null)
    {
        using var cert = GetOrCreateIdentity(storageDir, keyName);
        return ComputeFingerprint(cert);
    }

    public static X509Certificate2 RotateIdentity(string? storageDir = null, string? keyName = null)
    {
        lock (Sync)
        {
            return OpenOrCreateInternal(
                storageDir ?? DefaultStorageDirectory,
                keyName ?? DefaultKeyName,
                forceRotate: true);
        }
    }

    private static X509Certificate2 OpenOrCreateInternal(string dir, string keyName, bool forceRotate)
    {
        Directory.CreateDirectory(dir);
        return OperatingSystem.IsWindows()
            ? OpenOrCreateWindowsCng(dir, keyName, forceRotate)
            : OpenOrCreateUnixKeyPair(dir, forceRotate);
    }

    [SupportedOSPlatform("windows")]
    private static X509Certificate2 OpenOrCreateWindowsCng(string dir, string keyName, bool forceRotate)
    {
        var certPath = Path.Combine(dir, LeafFileName);

        if (forceRotate)
        {
            DeleteKeyIfExists(keyName);
            if (File.Exists(certPath)) File.Delete(certPath);
        }

        if (!forceRotate && keyName == DefaultKeyName)
        {
            var adopted = TryAdoptLegacyIdentity(dir, keyName, LegacyStorageDirectory, LegacyKeyName);
            if (adopted != null) return adopted;
        }

        if (!forceRotate && File.Exists(certPath) && CngKey.Exists(keyName))
        {
            using var existingKey = CngKey.Open(keyName);
            if (existingKey.ExportPolicy != CngExportPolicies.None)
                throw new AuthenticationException("Unexpected client key export policy.");
            using var leaf = X509CertificateLoader.LoadCertificateFromFile(certPath);
            using var ecdsa = new ECDsaCng(existingKey);
            if (!VerifyStoredOwnLeaf(leaf, ecdsa))
                throw new CryptographicException("Stored client certificate does not match CNG key; rotate explicitly to re-pair.");
            return leaf.CopyWithPrivateKey(ecdsa);
        }

        DeleteKeyIfExists(keyName);
        var parameters = new CngKeyCreationParameters
        {
            ExportPolicy = CngExportPolicies.None,
            KeyUsage = CngKeyUsages.Signing
        };
        using (var createdKey = CngKey.Create(CngAlgorithm.ECDsaP256, keyName, parameters))
        using (var signer = new ECDsaCng(createdKey))
        using (var issued = IssueSelfSignedLeaf(
            signer,
            "USBAnywhere PC",
            ClientAuthOid,
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddYears(3)))
        {
            File.WriteAllBytes(certPath, issued.RawData);
        }

        using var reopenedKey = CngKey.Open(keyName);
        using var reopenedSigner = new ECDsaCng(reopenedKey);
        using var publicLeaf = X509CertificateLoader.LoadCertificateFromFile(certPath);
        return publicLeaf.CopyWithPrivateKey(reopenedSigner);
    }

    /// <summary>
    /// Keeps the identity of a PC that paired with SnakeUSBIP, so its servers still recognise it in USBAnywhere.
    /// The private key cannot be exported, so it keeps being used under its original name; a later rotation
    /// creates our own. Returns null when this PC already has its own key or there is nothing valid to keep.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static X509Certificate2? TryAdoptLegacyIdentity(
        string dir, string keyName, string legacyDir, string legacyKeyName)
    {
        try
        {
            if (CngKey.Exists(keyName) || !CngKey.Exists(legacyKeyName)) return null;

            var certPath = Path.Combine(dir, LeafFileName);
            bool alreadyAdopted = File.Exists(certPath);
            var sourcePath = alreadyAdopted ? certPath : Path.Combine(legacyDir, LeafFileName);
            if (!File.Exists(sourcePath)) return null;

            using var legacyKey = CngKey.Open(legacyKeyName);
            if (legacyKey.ExportPolicy != CngExportPolicies.None) return null;
            using var leaf = X509CertificateLoader.LoadCertificateFromFile(sourcePath);
            using var ecdsa = new ECDsaCng(legacyKey);
            if (!VerifyStoredOwnLeaf(leaf, ecdsa)) return null;

            if (!alreadyAdopted) File.WriteAllBytes(certPath, leaf.RawData);
            return leaf.CopyWithPrivateKey(ecdsa);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static X509Certificate2 OpenOrCreateUnixKeyPair(string dir, bool forceRotate)
    {
        var certPath = Path.Combine(dir, LeafFileName);
        var keyPath = Path.Combine(dir, "secure_client.key");

        if (forceRotate)
        {
            if (File.Exists(keyPath)) File.Delete(keyPath);
            if (File.Exists(certPath)) File.Delete(certPath);
        }

        if (!forceRotate && File.Exists(certPath) && File.Exists(keyPath))
        {
            using var leaf = X509CertificateLoader.LoadCertificateFromFile(certPath);
            using var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(File.ReadAllBytes(keyPath), out _);
            if (!VerifyStoredOwnLeaf(leaf, key))
                throw new CryptographicException("Stored client certificate does not match private key; rotate explicitly to re-pair.");
            return leaf.CopyWithPrivateKey(key);
        }

        using var createdKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var issued = IssueSelfSignedLeaf(
            createdKey,
            "USBAnywhere PC",
            ClientAuthOid,
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddYears(3));
        File.WriteAllBytes(certPath, issued.RawData);
        using (var ks = new FileStream(keyPath, new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        }))
        {
            ks.Write(createdKey.ExportPkcs8PrivateKey());
        }

        using var reloadedKey = ECDsa.Create();
        reloadedKey.ImportPkcs8PrivateKey(File.ReadAllBytes(keyPath), out _);
        using var publicLeaf = X509CertificateLoader.LoadCertificateFromFile(certPath);
        return publicLeaf.CopyWithPrivateKey(reloadedKey);
    }

    [SupportedOSPlatform("windows")]
    private static void DeleteKeyIfExists(string keyName)
    {
        if (!CngKey.Exists(keyName)) return;
        using var k = CngKey.Open(keyName);
        k.Delete();
    }
}
