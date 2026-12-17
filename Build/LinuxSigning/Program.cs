using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Azure.CodeSigning;
using Azure.CodeSigning.Models;
using Azure.Identity;
using CloneDeploy_Agent.Linux;

if (args is ["verify", var path])
{
    var signed = JsonSerializer.Deserialize<LinuxRelease>(File.ReadAllBytes(path + ".sig"))!;
    signed.Verify();
    await using var file = File.OpenRead(path);
    await signed.VerifyFileAsync(file, default);
    Console.WriteLine($"Verified {signed.Version} {signed.Architecture}.");
    return;
}
if (args is not ["sign" or "interactive", var profile, var version, _, ..])
    throw new ArgumentException("Expected sign <profile.json> <version> <installer> ... or verify <installer>.");

var settings = JsonDocument.Parse(File.ReadAllBytes(profile)).RootElement;
string Setting(string key) => settings.GetProperty(key).GetString()!;
Azure.Core.TokenCredential credential = args[0] == "interactive" ? new InteractiveBrowserCredential() : new DefaultAzureCredential();
var client = new CertificateProfileClient(credential, new Uri(Setting("Endpoint")));
foreach (var pathToSign in args.Skip(3)) await SignAsync(pathToSign);

async Task SignAsync(string package)
{
    var arch = Path.GetFileNameWithoutExtension(package).Split('-')[^1];
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    var ct = timeout.Token;
    await using var input = File.OpenRead(package);
    var hash = await SHA256.HashDataAsync(input, ct);
    var release = new LinuxRelease(version, arch, input.Length, Convert.ToHexString(hash), [], [], []);
    var request = new SignRequest(SignatureAlgorithm.RS256, SHA256.HashData(release.Content()));
    request.FileHashList.Add(hash);
    var operation = await client.StartSignAsync(Setting("CodeSigningAccountName"), Setting("CertificateProfileName"), request, cancellationToken: ct);
    var result = (await operation.WaitForCompletionAsync(ct)).Value;
    if (result.Signature is null) throw new CryptographicException($"Signing failed: {result.Status}");
    var certificates = new X509Certificate2Collection();
    // The SDK can return the PKCS#7 certificate chain as base64 text.
    var encoded = result.SigningCertificate;
    if (encoded[0] == 'M') encoded = Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(encoded));
    if (encoded[0] == '-')
    {
        var pem = System.Text.Encoding.ASCII.GetString(encoded);
        encoded = Convert.FromBase64String(pem[PemEncoding.Find(pem).Base64Data]);
    }
    if (X509Certificate2.GetCertContentType(encoded) == X509ContentType.Pkcs7)
    {
        var cms = new SignedCms();
        cms.Decode(encoded);
        certificates.AddRange(cms.Certificates);
    }
    else certificates.Add(X509CertificateLoader.LoadCertificate(encoded));
    Console.WriteLine($"Microsoft signed the release with {certificates.Count} certificate(s).");
    var stamp = Rfc3161TimestampRequest.CreateFromData(result.Signature, HashAlgorithmName.SHA256,
        nonce: RandomNumberGenerator.GetBytes(16), requestSignerCertificates: true);
    using var http = new HttpClient();
    using var body = new ByteArrayContent(stamp.Encode());
    body.Headers.ContentType = new MediaTypeHeaderValue("application/timestamp-query");
    using var response = await http.PostAsync("http://timestamp.acs.microsoft.com", body, ct);
    response.EnsureSuccessStatusCode();
    var token = stamp.ProcessResponse(await response.Content.ReadAsByteArrayAsync(ct), out _);
    foreach (var cert in token.AsSignedCms().Certificates) certificates.Add(cert);
    using var chain = new X509Chain();
    chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
    chain.ChainPolicy.ExtraStore.AddRange(certificates);
    var all = new Dictionary<string, byte[]>();
    foreach (var cert in certificates)
    {
        chain.Build(cert);
        foreach (var item in chain.ChainElements)
            all[item.Certificate.Thumbprint] = item.Certificate.RawData;
    }
    release = release with { Certificates = all.Values.ToArray(), Signature = result.Signature, Timestamp = token.AsSignedCms().Encode() };
    release.Verify();
    File.WriteAllBytes(package + ".sig", JsonSerializer.SerializeToUtf8Bytes(release));
    Console.WriteLine($"Signed and verified {arch} {version}.");
}
