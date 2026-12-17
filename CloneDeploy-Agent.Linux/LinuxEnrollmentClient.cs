using System.Runtime.InteropServices;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Linux;

public sealed class LinuxEnrollmentClient(UnixConfiguration configuration, UnixIdentity identity, UnixStateStore store)
    : UnixEnrollmentClient(configuration, identity, store.DirectoryPath, AgentPlatform.Linux, GetArchitecture(),
        typeof(LinuxEnrollmentClient).Assembly.GetName().Version!.ToString(), ReadHardwareUuid())
{
    private bool clearProvisioningKey = configuration.ProvisioningKey.Length > 0;
    private readonly UnixConfiguration enrolledConfiguration = configuration with { ProvisioningKey = "" };

    protected override Task AfterCheckinAsync(HttpClient authenticated, Checkin result,
        IReadOnlyList<AgentUserLogin>? logins, CancellationToken ct)
    {
        // Only remove the bootstrap secret after the persisted identity has authenticated.
        if (clearProvisioningKey)
        {
            store.Save("configuration.json", enrolledConfiguration);
            clearProvisioningKey = false;
        }
        return Task.CompletedTask;
    }

    private static string GetArchitecture() => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 => "x64",
        Architecture.Arm64 => "arm64",
        _ => throw new PlatformNotSupportedException("Linux requires x64 or ARM64.")
    };

    internal static string? ReadHardwareUuid()
    {
        if (!OperatingSystem.IsLinux()) return null;
        try
        {
            var value = File.ReadAllText("/sys/class/dmi/id/product_uuid").Trim();
            return Guid.TryParse(value, out var id) && id != Guid.Empty ? id.ToString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // DMI is optional, particularly on ARM systems.
            return null;
        }
    }
}
