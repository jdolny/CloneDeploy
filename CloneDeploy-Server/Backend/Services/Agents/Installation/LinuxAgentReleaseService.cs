using System.Text.Json;
using CloneDeploy_Agent.Linux;

namespace CloneDeploy_Server.Backend.Services;

public sealed class LinuxAgentReleaseService(string folder, IReadOnlyList<string> sources)
{
    private readonly SemaphoreSlim publication = new(1, 1);
    private readonly Dictionary<string, LinuxRelease> prepared = [];
    private string Installer(LinuxRelease release) => Path.Combine(folder, release.Sha256 + ".run");
    private string CurrentPath(string arch) => Path.Combine(folder, arch + ".json");

    private static async Task<LinuxRelease> ReadAsync(string path, string arch, CancellationToken ct)
    {
        if (new FileInfo(path).Length > 96 * 1024) throw new InvalidDataException("Oversized Linux release signature.");
        var release = JsonSerializer.Deserialize<LinuxRelease>(await File.ReadAllBytesAsync(path, ct));
        if (release?.Architecture != arch) throw new InvalidDataException("Incorrect Linux installer architecture.");
        release.Verify();
        return release;
    }

    private async Task<LinuxRelease?> LoadAsync(string arch, CancellationToken ct)
    {
        if (arch is not ("x64" or "arm64")) throw new InvalidDataException("Unsupported Linux architecture.");
        if (!prepared.TryGetValue(arch, out var current))
        {
            if (!File.Exists(CurrentPath(arch))) return null;
            try { current = await ReadAsync(CurrentPath(arch), arch, ct); }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or System.Security.Cryptography.CryptographicException)
            {
                // Never let damaged metadata break routine check-ins or prevent re-preparation.
                return null;
            }
            if (!File.Exists(Installer(current))) return null;
            await using var file = File.OpenRead(Installer(current));
            try { await current.VerifyFileAsync(file, ct); }
            catch (InvalidDataException) { return null; }
            prepared[arch] = current;
        }
        return File.Exists(Installer(current)) ? current : null;
    }

    public async Task<LinuxRelease?> CurrentAsync(string arch, CancellationToken ct)
    {
        await publication.WaitAsync(ct);
        try { return await LoadAsync(arch, ct); }
        finally { publication.Release(); }
    }

    public async Task<Stream?> OpenAsync(string arch, string hash, CancellationToken ct)
    {
        var release = await CurrentAsync(arch, ct);
        return release?.Sha256 == hash ? File.OpenRead(Installer(release)) : null;
    }

    private string? Source(string arch)
    {
        if (arch is not ("x64" or "arm64")) throw new InvalidDataException("Unsupported Linux architecture.");
        var name = $"CloneDeploy-Agent-Linux-{arch}.run";
        return sources.Select(directory => Path.Combine(directory, name)).FirstOrDefault(path => File.Exists(path + ".sig"));
    }

    internal async Task<string?> BuiltVersionAsync(string arch, CancellationToken ct)
    {
        var source = Source(arch);
        return source == null ? null : (await ReadAsync(source + ".sig", arch, ct)).Version;
    }

    internal async Task<bool> PrepareAsync(string arch, CancellationToken ct)
    {
        var source = Source(arch) ?? throw new InvalidDataException($"Signed Linux agent {arch} is missing.");
        var release = await ReadAsync(source + ".sig", arch, ct);
        Directory.CreateDirectory(folder);
        var staging = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        await publication.WaitAsync(ct);
        try
        {
            var current = await LoadAsync(arch, ct);
            if (current != null && Version.Parse(current.Version) >= Version.Parse(release.Version)) return false;
            await using (var input = File.OpenRead(source))
            await using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                if (input.Length != release.Length) throw new InvalidDataException("Incorrect Linux installer size.");
                await input.CopyToAsync(output, ct);
                output.Position = 0;
                await release.VerifyFileAsync(output, ct);
            }
            File.Move(staging, Installer(release), overwrite: true);
            await File.WriteAllBytesAsync(staging, JsonSerializer.SerializeToUtf8Bytes(release), ct);
            File.Move(staging, CurrentPath(arch), overwrite: true);
            prepared[arch] = release;
            return true;
        }
        finally
        {
            publication.Release();
            File.Delete(staging);
        }
    }
}
