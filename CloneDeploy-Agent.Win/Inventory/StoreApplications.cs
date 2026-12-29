using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent;

internal static class StoreApplications
{
    // The agent runs as SYSTEM. Collect main packages registered to at least one
    // user, without exporting profile identities, frameworks or staged packages.
    private const string Query = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
        $apps = @(Get-AppxPackage -AllUsers -PackageTypeFilter Main |
            Where-Object { $_.PackageUserInformation.InstallState -contains 'Installed' } |
            Select-Object Name, PackageFamilyName, Publisher, Version)
        ConvertTo-Json -InputObject $apps -Compress
        """;

    public static List<InventorySoftware> Collect(CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8, RedirectStandardError = true,
                ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", Query }
            }
        };
        process.Start();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
            Task.WhenAll(output, error).GetAwaiter().GetResult();
            if (process.ExitCode != 0) throw new InvalidOperationException($"Store inventory exited with code {process.ExitCode}.");
            return Parse(output.Result);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Store inventory exceeded 45 seconds.");
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }

    private sealed record Package(string Name, string PackageFamilyName, string Publisher, string Version);

    internal static List<InventorySoftware> Parse(string json)
    {
        var result = new List<InventorySoftware>();
        foreach (var package in JsonSerializer.Deserialize<Package[]>(json) ?? [])
        {
            if (string.IsNullOrWhiteSpace(package.Name) || string.IsNullOrWhiteSpace(package.PackageFamilyName)
                || !Version.TryParse(package.Version, out var version)) continue;
            var publisher = package.Publisher ?? "";
            if (publisher.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
                publisher = publisher[3..].Split(", ", 2)[0].Trim('"');
            result.Add(new()
            {
                Name = package.Name, PackageId = package.PackageFamilyName, Publisher = publisher,
                Version = package.Version, Major = version.Major, Minor = version.Minor,
                Build = Math.Max(0, version.Build), Revision = Math.Max(0, version.Revision)
            });
        }
        return result.DistinctBy(x => (x.PackageId, x.Version)).ToList();
    }
}
