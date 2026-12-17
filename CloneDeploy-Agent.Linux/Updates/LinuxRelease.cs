using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace CloneDeploy_Agent.Linux;

public sealed record LinuxRelease(string Version, string Architecture, long Length, string Sha256,
    byte[][] Certificates, byte[] Signature, byte[] Timestamp)
{
    // Microsoft Identity Verification Root Certificate Authority 2020 and the
    // same durable Microsoft signing profile as the signed CloneDeploy Windows MSI.
    internal const string Root = "5367F20C7ADE0E2BCA790915056D086B720C33C1FA2A2661ACF787E3292E1270";
    internal const string Profile = "1.3.6.1.4.1.311.97.361738051.886811722.138969027.505909898";

    public byte[] Content()
    {
        if (!System.Version.TryParse(Version, out var version) || version.Revision < 0 || version.ToString() != Version ||
            Architecture is not ("x64" or "arm64") || Length is <= 0 or > 536870912 ||
            Sha256 is not { Length: 64 } || !Sha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid Linux release metadata.");
        return Encoding.UTF8.GetBytes(FormattableString.Invariant($"CloneDeploy-Agent-Linux-v1\n{Version}\n{Architecture}\n{Length}\n{Sha256}\n"));
    }

    public void Verify() => Verify(Root);

    internal void Verify(string root)
    {
        var data = Content();
        if (Certificates is not { Length: > 0 and <= 16 } || Signature is not { Length: > 0 } ||
            !Rfc3161TimestampToken.TryDecode(Timestamp, out var stamp, out var consumed) || consumed != Timestamp.Length ||
            stamp.TokenInfo.HashAlgorithmId.Value != "2.16.840.1.101.3.4.2.1" ||
            !stamp.VerifySignatureForData(Signature, out var tsa) || tsa is null ||
            stamp.TokenInfo.Timestamp > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new CryptographicException("Invalid Microsoft timestamp.");
        using var chain = new X509Chain();
        var policy = chain.ChainPolicy;
        policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        policy.DisableCertificateDownloads = true;
        policy.RevocationMode = X509RevocationMode.NoCheck;
        policy.VerificationTime = stamp.TokenInfo.Timestamp.UtcDateTime;
        foreach (var raw in Certificates)
        {
            var certificate = X509CertificateLoader.LoadCertificate(raw);
            policy.ExtraStore.Add(certificate);
            if (certificate.GetCertHashString(HashAlgorithmName.SHA256) == root)
                policy.CustomTrustStore.Add(certificate);
        }
        using var timestampChain = new X509Chain { ChainPolicy = policy.Clone() };
        timestampChain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.8"));
        if (!timestampChain.Build(tsa)) throw new CryptographicException("Untrusted timestamp authority.");
        policy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.3"));
        foreach (var cert in policy.ExtraStore)
        {
            if (!cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(e => e.EnhancedKeyUsages[Profile] != null)) continue;
            using var key = cert.GetRSAPublicKey();
            if (key?.VerifyData(data, Signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1) == true && chain.Build(cert)) return;
        }
        throw new CryptographicException("Linux release signature or publisher is invalid.");
    }

    public async Task VerifyFileAsync(Stream stream, CancellationToken ct)
    {
        if (stream.Length != Length || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) != Sha256)
            throw new InvalidDataException("Linux installer hash or length mismatch.");
    }
}
