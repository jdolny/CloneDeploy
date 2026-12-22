using System.Buffers;
using System.IO.Compression;
using System.Text.Json;

namespace CloneDeploy_Agent.Contracts;

public enum InterfaceAdmin { Unknown, Up, Down, Testing }
public enum InterfaceOper { Missing, Up, Down, Testing, Unknown, Dormant, NotPresent, LowerLayerDown }

public sealed record SnmpInterface(int Index, string? Name, string? Description, string? Alias, int Type,
    InterfaceAdmin Admin, InterfaceOper Oper, long? SpeedBps, bool? Connector, int? Pvid = null, double? PoeWatts = null, bool? Trunk = null)
{
    public bool Valid() => Pvid is null or >= 1 and <= 4094 && PoeWatts is null or >= 0 and <= 1000 &&
        Index > 0 && Type >= 0 && Enum.IsDefined(Admin) && Enum.IsDefined(Oper) &&
        SpeedBps is null or (> 0 and <= 4294967295000000L) && Text(Name, 64) && Text(Description, 128) && Text(Alias, 128);
    private static bool Text(string? s, int max) => s == null || s.Length <= max && !s.Any(char.IsControl);
}

// Leave room for base64 expansion, the system GET and SignalR framing in a 64 KiB reply.
public sealed record SnmpInterfaces(SnmpInterface[] Rows, bool Truncated)
{
    public Dictionary<int, string>? MemberMacs { get; set; }
    public const int MaxRows = 1024;
    public const int MaxPayload = 32 * 1024;
    private const int MaxJson = 1024 * 1024;

    public byte[] Pack()
    {
        var packet = new byte[MaxPayload];
        var current = this;
        while (true)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(current);
            if (json.Length <= MaxJson && BrotliEncoder.TryCompress(json, packet, out var length, quality: 3, window: 18))
                return packet[..length];
            if (current.Rows.Length <= 1) throw new InvalidDataException();
            current = current with { Rows = current.Rows[..(current.Rows.Length * 3 / 4)], Truncated = true };
        }
    }

    public static SnmpInterfaces? Unpack(byte[]? payload)
    {
        if (payload is not { Length: > 0 and <= MaxPayload }) return null;
        var buffer = ArrayPool<byte>.Shared.Rent(MaxJson);
        try
        {
            if (!BrotliDecoder.TryDecompress(payload, buffer.AsSpan(0, MaxJson), out var length)) return null;
            var data = JsonSerializer.Deserialize<SnmpInterfaces>(buffer.AsSpan(0, length));
            if (data?.Rows is not { Length: <= MaxRows }) return null;
            if (data.MemberMacs is { } macs && (macs.Count > 64 || macs.Any(pair =>
                    pair.Key is < 1 or > 255 || pair.Value is not { Length: 17 } ||
                    pair.Value.Where((c, i) => i % 3 == 2 ? c != ':' : !char.IsAsciiHexDigit(c)).Any()))) return null;
            var last = 0;
            foreach (var row in data.Rows)
            {
                if (row == null || !row.Valid() || row.Index <= last) return null;
                last = row.Index;
            }
            return data;
        }
        catch (JsonException) { return null; }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }
}
