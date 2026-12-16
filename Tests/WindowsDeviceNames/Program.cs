using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent;
using CloneDeploy_Server.Backend;
using CloneDeploy_Server.Backend.Data;
using CloneDeploy_Server.Backend.Data.Models;
using CloneDeploy_Server.Backend.Enum;
using CloneDeploy_Server.Backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

const string prefix = "LAB-G256S214100";
const string first = prefix + "034580";
const string second = prefix + "034860";
static void Check(bool value, string description)
{
    if (!value) throw new InvalidOperationException(description);
    Console.WriteLine($"Passed {description}");
}

var select = typeof(WindowsDeviceName).GetMethod("Select", BindingFlags.Static | BindingFlags.NonPublic)!
    .CreateDelegate<Func<string?, string, string>>();
Check(!string.IsNullOrWhiteSpace(WindowsDeviceName.Read()), "local Windows name lookup");
Check(select(first, prefix) == first && select(second, prefix) == second, "distinct long labels");
Check(select("lab", "LAB") == "LAB", "existing name casing");
foreach (var invalid in new[] { null, "", " ", "bad\nname", "host.domain", new string('x', 129) })
    Check(select(invalid, prefix) == prefix, "fallback to NetBIOS");

// Use only a disposable, local PostgreSQL cluster. The runner creates a fresh database per invocation.
var password = Environment.GetEnvironmentVariable("HOSTNAME_TEST_PASSWORD")
    ?? throw new InvalidOperationException("Set HOSTNAME_TEST_PASSWORD for a disposable PostgreSQL cluster on localhost:55479 with user hostnametest.");
var connection = new Npgsql.NpgsqlConnectionStringBuilder
{
    Host = "127.0.0.1", Port = 55479, Username = "hostnametest", Password = password,
    Database = $"hostname_test_{Guid.NewGuid():N}", Pooling = false
};
var factory = new TestFactory(new DbContextOptionsBuilder<CloneDeployDbContext>().UseNpgsql(connection.ConnectionString).Options);
await using var db = await factory.CreateContextAsync();
await db.Database.EnsureCreatedAsync();
var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
db.AppSettings.Add(new AppSetting
{
    Name = "AgentProvisioning.Configuration",
    Value = JsonSerializer.Serialize(new
    {
        Options = new AgentProvisioningOptionsDto(RequireApproval: false) { AutoApproveResetRequests = true },
        KeyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))), ConfiguredByUserId = 1
    })
});
using var rsa = RSA.Create(2048);
var authority = new CertificateRequest("CN=Test CA", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
authority.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
using var issuer = authority.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(3));
db.AppCertificates.Add(new AppCertificate
{
    Serial = issuer.SerialNumber, SubjectName = issuer.Subject, Type = CertificateType.Authority,
    PasswordEncrypted = password, PfxBlob = issuer.Export(X509ContentType.Pfx, password),
    NotBeforeUtc = issuer.NotBefore.ToUniversalTime(), NotAfterUtc = issuer.NotAfter.ToUniversalTime()
});
await db.SaveChangesAsync();
var service = new AgentEnrollmentService(factory, new TestSecrets(), null!, TimeProvider.System);
AgentEnrollmentRequestDto Request(string name, Guid uuid, bool reset = false)
{
    using var client = RSA.Create(2048);
    var csr = new CertificateRequest("CN=Test", client, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    return new(key, name, Guid.NewGuid(), csr.CreateSigningRequestPem(), reset) { HardwareUuid = uuid.ToString() };
}
async Task Conflict(AgentEnrollmentRequestDto request)
{
    try { await service.EnrollAsync(request); }
    catch (AgentEnrollmentException ex) when (ex.StatusCode == 409) { return; }
    throw new Exception("Expected enrollment conflict.");
}
var hardware = Guid.NewGuid();
var original = Request(prefix, hardware);
var enrolled = await service.EnrollAsync(original);
var another = await service.EnrollAsync(Request(second, Guid.NewGuid()));
Check(another.DeviceGuid != enrolled.DeviceGuid, "shared prefix alone cannot claim the existing record");
var retry = await service.EnrollAsync(original with { DeviceName = first });
Check(retry.DeviceGuid == enrolled.DeviceGuid && retry.CertificatePem == enrolled.CertificatePem, "retry preserves certificate");
await Conflict(Request(first, hardware));
await Conflict(Request(second, hardware, true));
var reset = Request(first, hardware, true);
var restored = await service.EnrollAsync(reset);
Check(restored.DeviceGuid == enrolled.DeviceGuid, "full reset finds the legacy record by hardware");
var normal = Request(first, hardware, true) with { InstallationId = reset.InstallationId };
var normalResult = await service.EnrollAsync(normal);
Check(normalResult.DeviceGuid == enrolled.DeviceGuid, "normal reset preserves identity");
await Conflict(Request(second, hardware, true));
await Conflict(Request(first, Guid.NewGuid(), true));
Check((await service.EnrollAsync(normal)).CertificatePem == normalResult.CertificatePem,
    "conflicting hardware cannot take over a full-name record");
var old = await service.EnrollAsync(Request(prefix, Guid.NewGuid()));
var previous = await db.Devices.AsNoTracking().SingleAsync(x => x.Guid == old.DeviceGuid);
var checkins = new AgentCheckinService(factory, TimeProvider.System, new DeviceTaskQueue(factory, TimeProvider.System),
    NullLogger<AgentCheckinService>.Instance);
var check = await checkins.CheckInAsync(previous.Id, previous.Guid, new("1.0") { ComputerName = prefix + "034863" }, null, default);
var updated = await db.Devices.AsNoTracking().SingleAsync(x => x.Id == previous.Id);
Check(check.Success && updated.Name == prefix + "034863" && updated.Guid == previous.Guid &&
    updated.InstallationId == previous.InstallationId && await db.Devices.CountAsync() == 3, "check-in updates only the intended record");
Check(await db.Devices.AnyAsync(x => x.Guid == another.DeviceGuid && x.Name == second), "other long name unchanged");
var preCreated = new Device { Guid = Guid.NewGuid(), Name = prefix, UUID = Guid.NewGuid().ToString(), ProvisionStatus = DeviceProvisionStatus.PreProvisioned };
db.Devices.Add(preCreated);
await db.SaveChangesAsync();
var preEnrollment = await service.EnrollAsync(Request(prefix + "034946", Guid.Parse(preCreated.UUID)));
Check(preEnrollment.DeviceGuid == preCreated.Guid, "pre-provisioned short name matches by UUID");
var macRequest = Request(prefix, Guid.NewGuid()) with { MacAddresses = ["02AABBCCDD01"] };
var macDevice = await service.EnrollAsync(macRequest);
var macReset = Request(prefix + "034947", Guid.NewGuid(), true) with { HardwareUuid = null, MacAddresses = ["02:AA:BB:CC:DD:01"] };
Check((await service.EnrollAsync(macReset)).DeviceGuid == macDevice.DeviceGuid, "legacy MAC match without UUID");

sealed class TestFactory(DbContextOptions<CloneDeployDbContext> options) : ICloneDeployDbFactory
{
    public Task<CloneDeployDbContext> CreateContextAsync() => Task.FromResult(new CloneDeployDbContext(options));
}
sealed class TestSecrets : ISecretProtector
{
    public string Protect(string value) => value;
    public string Unprotect(string value) => value;
}
