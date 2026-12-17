using System.Diagnostics;
using System.Text.Json;

namespace CloneDeploy_Agent.Linux;

internal sealed class LinuxAgentUpdater(UnixStateStore store)
{
    private sealed record Retry(string Hash, DateTimeOffset After);
    private const string RetryFile = "agent-update-retry.json";

    internal async Task<bool> TryInstallAsync(HttpClient client, LinuxRelease offer, string prepared, CancellationToken ct)
    {
        if (offer.Version != prepared || offer.Architecture != LinuxEnrollmentClient.GetArchitecture() ||
            !Version.TryParse(offer.Version, out var target) || target <= LinuxEnrollmentClient.InstalledVersion)
            throw new InvalidDataException("Unexpected Linux agent release.");

        var retry = store.Read<Retry>(RetryFile);
        if (retry?.Hash == offer.Sha256 && retry.After > DateTimeOffset.UtcNow) return false;
        offer.Verify();
        store.Save(RetryFile, new Retry(offer.Sha256, DateTimeOffset.UtcNow.AddHours(1)));
        var file = Path.Combine(store.DirectoryPath, "agent-update.run");
        var temp = file + ".part";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        try
        {
            using var response = await AgentResponseVerification.DownloadAsync(client,
                $"api/agent/v1/linux-updates/{offer.Architecture}/{offer.Sha256}", offer.Sha256, timeout.Token);
            response.EnsureSuccessStatusCode();
            await using (var output = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token))
            {
                await CopyVerifiedAsync(input, output, offer, timeout.Token);
            }
            File.Move(temp, file, true);
            await File.WriteAllBytesAsync(file + ".sig", JsonSerializer.SerializeToUtf8Bytes(offer), timeout.Token);
            // A separate transient service survives the agent stop and runs outside
            // the agent's read-only /opt mount. Use the installed verifier again under
            // the install lock to prevent a concurrent upgrade becoming a downgrade.
            using var process = Process.Start(new ProcessStartInfo("/usr/bin/systemd-run")
            {
                UseShellExecute = false,
                ArgumentList = { "--collect", "--unit=clonedeploy-agent-update", "--property=UMask=0077",
                    "/bin/bash", file, "--update" }
            }) ?? throw new InvalidOperationException("Could not launch systemd-run.");
            await process.WaitForExitAsync(timeout.Token);
            if (process.ExitCode != 0) throw new InvalidOperationException("systemd-run rejected the Linux agent update.");
            Console.WriteLine($"Started Linux agent update to {target}.");
            return true;
        }
        finally { File.Delete(temp); }
    }

    internal static async Task CopyVerifiedAsync(Stream input, Stream output, LinuxRelease offer, CancellationToken ct)
    {
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await input.ReadAsync(buffer, ct)) > 0)
        {
            if (output.Position + count > offer.Length) throw new InvalidDataException("Oversized Linux installer.");
            await output.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        output.Position = 0;
        await offer.VerifyFileAsync(output, ct);
    }

    internal static async Task VerifyInstallerAsync(string path, bool upgrade, CancellationToken ct)
    {
        var release = JsonSerializer.Deserialize<LinuxRelease>(await File.ReadAllBytesAsync(path + ".sig", ct))
            ?? throw new InvalidDataException("Missing Linux agent signature.");
        release.Verify();
        if (upgrade && (release.Architecture != LinuxEnrollmentClient.GetArchitecture() ||
            Version.Parse(release.Version) <= LinuxEnrollmentClient.InstalledVersion))
            throw new InvalidDataException("Refusing incompatible or older Linux agent package.");
        await using var file = File.OpenRead(path);
        await release.VerifyFileAsync(file, ct);
        Console.WriteLine($"Verified Linux agent {release.Version} ({release.Architecture}).");
    }
}
