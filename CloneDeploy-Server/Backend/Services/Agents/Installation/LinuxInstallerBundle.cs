using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json;
using CloneDeploy_Agent.Linux;

namespace CloneDeploy_Server.Backend.Services;

internal static class LinuxInstallerBundle
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    internal static async Task WriteAsync(Stream output, LinuxRelease release, Stream package, byte[] enrollment, CancellationToken ct)
    {
        release.Verify();
        await release.VerifyFileAsync(package, ct);
        package.Position = 0;
        var name = $"CloneDeploy-Agent-Linux-{release.Architecture}.run";
        await using var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true);
        await using var tar = new TarWriter(gzip, TarEntryFormat.Ustar, leaveOpen: true);

        async Task AddAsync(string filename, Stream content, UnixFileMode mode)
        {
            var entry = new UstarTarEntry(TarEntryType.RegularFile, filename)
            {
                Mode = mode, DataStream = content
            };
            await tar.WriteEntryAsync(entry, ct);
        }

        using var signature = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(release));
        using var configuration = new MemoryStream(enrollment);
        await AddAsync(name, package, Private | UnixFileMode.UserExecute);
        await AddAsync(name + ".sig", signature, Private);
        await AddAsync("enrollment.json", configuration, Private);
    }
}
