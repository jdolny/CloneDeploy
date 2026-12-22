using System.Buffers;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;
using Microsoft.Win32.SafeHandles;

namespace CloneDeploy_Agent.Monitoring;

internal sealed class LogFileTail(string directory, Guid device, AgentMonitor rule,
    LogPatternSettings settings, Func<string, bool> match, DetectionWindow? window = null, DetectionMatcher? matcher = null) : IDisposable
{
    private const int MaxLine = 65536;
    private const int MaxBytes = 16 * 1024 * 1024;
    private readonly string checkpoint = Path.Combine(directory, "monitor-logs", $"{device:N}-{rule.Id}-{rule.Revision:N}.json");
    private sealed record Position(string Identity, long Offset, string Anchor, bool Skip);
    private sealed record Batch(long At, int Count);
    private sealed record State(Position Position, List<Batch> Matches, DetectionWindow.Bucket[]? Groups = null);
    private State? saved;
    private SafeFileHandle? previous;

    internal async Task<int> CountAsync(long now, long cutoff, CancellationToken ct)
    {
        if (saved == null && File.Exists(checkpoint))
            saved = JsonSerializer.Deserialize<State>(await File.ReadAllTextAsync(checkpoint, ct)) ?? throw new InvalidDataException();
        window?.Begin(cutoff, saved?.Groups ?? []);
        var path = Resolve(settings.Path);
        SafeFileHandle? current = Open(path);
        try
        {
            var identity = Identity(current);
            var position = saved?.Position;
            int count = 0, remaining = MaxBytes;
            if (position == null)
            {
                // A new assignment follows new lines, including after a partial line at enrollment.
                long end = RandomAccess.GetLength(current);
                position = At(current, identity, end, end > 0 && ReadBefore(current, end, 1)[0] != 10);
            }
            else
            {
                if (position.Identity != identity)
                {
                    // We keep the old handle open between samples to drain writes made just before a rename.
                    if (previous != null)
                    {
                        position = Scan(previous, now, position, ref count, ref remaining, ct);
                        if (position.Offset < RandomAccess.GetLength(previous) && remaining == 0)
                            return await SaveAsync(position, count, now, cutoff, true, ct);
                    }
                    position = new(identity, 0, "", false);
                }
                position = Scan(current, now, position, ref count, ref remaining, ct);
            }
            var behind = remaining == 0 && position.Offset < RandomAccess.GetLength(current);
            try { return await SaveAsync(position, count, now, cutoff, behind, ct); }
            finally
            {
                if (saved?.Position.Identity == identity)
                {
                    previous?.Dispose();
                    previous = current;
                    current = null;
                }
            }
        }
        finally { current?.Dispose(); }
    }

    private Position Scan(SafeFileHandle handle, long now, Position start, ref int count, ref int remaining, CancellationToken ct)
    {
        var end = RandomAccess.GetLength(handle);
        var offset = start.Offset;
        var skip = start.Skip;
        // The anchor also detects copy-truncate followed by regrowth past the saved offset.
        if (offset > end || offset > 0 && Anchor(handle, offset) != start.Anchor)
        {
            offset = 0;
            skip = false;
        }
        var committed = offset;
        if (offset == end || remaining == 0)
            return offset == start.Offset ? start : At(handle, start.Identity, offset, skip);
        var buffer = ArrayPool<byte>.Shared.Rent(MaxLine);
        var line = ArrayPool<byte>.Shared.Rent(MaxLine);
        try
        {
            int used = 0;
            while (offset < end && remaining > 0)
            {
                ct.ThrowIfCancellationRequested();
                int length = RandomAccess.Read(handle, buffer.AsSpan(0, (int)Math.Min(end - offset, Math.Min(MaxLine, remaining))), offset);
                if (length == 0) throw new EndOfStreamException();
                remaining -= length;
                for (var index = 0; index < length;)
                {
                    var rest = buffer.AsSpan(index, length - index);
                    var n = rest.IndexOf((byte)10);
                    var part = n < 0 ? rest : rest[..n];
                    if (used + part.Length > MaxLine) skip = true;
                    if (!skip)
                    {
                        part.CopyTo(line.AsSpan(used));
                        used += part.Length;
                    }
                    index += part.Length + (n < 0 ? 0 : 1);
                    if (n >= 0)
                    {
                        if (!skip && count < settings.Count)
                        {
                            if (used > 0 && line[used - 1] == 13) used--;
                            var text = Encoding.UTF8.GetString(line, 0, used);
                            if (window != null) window.Add(now, matcher!.Line(text));
                            else if (match(text)) count++;
                        }
                        used = 0;
                        skip = false;
                        committed = offset + index;
                    }
                }
                offset += length;
                if (skip) committed = offset;
            }
            // An unfinished line is reread from the file. Never persist log text.
            return At(handle, start.Identity, committed, skip);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            ArrayPool<byte>.Shared.Return(line, clearArray: true);
        }
    }

    private async Task<int> SaveAsync(Position position, int count, long now, long cutoff, bool behind, CancellationToken ct)
    {
        var matches = saved?.Matches.Where(m => m.At > cutoff).ToList() ?? [];
        if (count > 0) matches.Add(new(now, count));
        long total = matches.Sum(m => (long)m.Count);
        if (saved?.Position != position || count > 0 || saved.Matches.Count != matches.Count)
        {
            var parent = Path.GetDirectoryName(checkpoint)!;
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(parent);
            else Directory.CreateDirectory(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var update = new State(position, matches, window?.Snapshot());
            var temp = checkpoint + "." + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(update), ct);
                File.Move(temp, checkpoint, true);
                saved = update;
            }
            finally { File.Delete(temp); }
        }
        if (behind && total < settings.Count) throw new IOException("Log reader catching up.");
        return (int)Math.Min(total, settings.Count);
    }

    private static Position At(SafeFileHandle handle, string identity, long offset, bool skip) =>
        new(identity, offset, offset == 0 ? "" : Anchor(handle, offset), skip);

    private static string Anchor(SafeFileHandle handle, long offset) =>
        Convert.ToHexString(SHA256.HashData(ReadBefore(handle, offset, 256)));

    private static byte[] ReadBefore(SafeFileHandle handle, long offset, int limit)
    {
        var bytes = new byte[Math.Min(limit, offset)];
        if (RandomAccess.Read(handle, bytes, offset - bytes.Length) != bytes.Length) throw new EndOfStreamException();
        return bytes;
    }

    private static string Resolve(string path)
    {
        if (!Path.IsPathFullyQualified(path) || OperatingSystem.IsWindows() && path[1] != ':')
            throw new InvalidDataException("Expected an absolute local log path.");
        var filename = Path.GetFileName(path);
        if (filename.IndexOfAny(['*','?']) < 0) return path;
        return Directory.EnumerateFiles(Path.GetDirectoryName(path)!, filename)
            .Max(StringComparer.Ordinal) ?? throw new FileNotFoundException();
    }

    internal static SafeFileHandle Open(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Expected a regular log file.");
        if (OperatingSystem.IsWindows())
            return File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        // Open without blocking on FIFOs or following a symlink substituted after the attribute check.
        const int linux = 0x800 | 0x20000 | 0x80000, darwin = 0x4 | 0x100 | 0x1000000;
        var fd = open(path, OperatingSystem.IsMacOS() ? darwin : linux);
        if (fd < 0) throw new Win32Exception();
        return new SafeFileHandle(fd, ownsHandle: true);
    }

    internal static string Identity(SafeFileHandle handle)
    {
        if (OperatingSystem.IsWindows())
        {
            if (!GetFileInformationByHandle(handle, out var info)) throw new Win32Exception();
            return $"{info.Volume}-{info.High}-{info.Low}";
        }
        if (OperatingSystem.IsMacOS()) return File.GetCreationTimeUtc(handle).Ticks.ToString();
        const int emptyPath = 0x1000, typeAndInode = 0x101;
        if (statx(handle, "", emptyPath, typeAndInode, out var stat) != 0) throw new Win32Exception();
        if ((stat.Mode & 0xf000) != 0x8000) throw new InvalidDataException("Expected regular file.");
        return $"{stat.Major}-{stat.Minor}-{stat.Inode}";
    }

    [StructLayout(LayoutKind.Explicit, Size = 52)]
    private struct FileInfo
    {
        [FieldOffset(28)] public uint Volume;
        [FieldOffset(44)] public uint High;
        [FieldOffset(48)] public uint Low;
    }

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Statx
    {
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(136)] public uint Major;
        [FieldOffset(140)] public uint Minor;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfo info);
    [DllImport("libc", SetLastError = true)]
    private static extern int open(string path, int flags);
    [DllImport("libc", SetLastError = true)]
    private static extern int statx(SafeFileHandle fd, string path, int flags, int mask, out Statx result);

    public void Dispose() => previous?.Dispose();
}
