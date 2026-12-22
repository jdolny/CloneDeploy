using System.Formats.Asn1;
using System.Text;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

// LDAPv3 simple BindRequest and BindResponse. Credentials are allowed only over validated LDAPS.
internal static class DirectoryCheck
{
    internal static async Task<NetworkOutcome> BindAsync(Stream stream, ServiceAccess? access, CancellationToken ct)
    {
        if (access != null && string.IsNullOrWhiteSpace(access.Username)) return NetworkOutcome.Blocked;
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            using (writer.PushSequence(new Asn1Tag(TagClass.Application, 0, true)))
            {
                writer.WriteInteger(3);
                writer.WriteOctetString(Encoding.UTF8.GetBytes(access?.Username ?? ""));
                writer.WriteOctetString(Encoding.UTF8.GetBytes(access?.Secret ?? ""), new Asn1Tag(TagClass.ContextSpecific, 0));
            }
        }
        await stream.WriteAsync(writer.Encode(), ct);
        var buffer = new byte[16384];
        var count = 0;
        while (count < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(count), ct);
            if (n == 0) break;
            count += n;
            if (!AsnDecoder.TryReadEncodedValue(buffer.AsSpan(0, count), AsnEncodingRules.BER,
                out _, out _, out _, out _)) continue;
            try
            {
                var message = new AsnReader(buffer.AsMemory(0, count), AsnEncodingRules.BER).ReadSequence();
                if (message.ReadInteger() != 1) break;
                var response = message.ReadSequence(new Asn1Tag(TagClass.Application, 1, true));
                var result = response.ReadEnumeratedBytes();
                response.ReadOctetString();
                response.ReadOctetString();
                return result.Length == 1 && result.Span[0] == 0 ? NetworkOutcome.Available : NetworkOutcome.AuthenticationRejected;
            }
            catch (AsnContentException) { break; }
        }
        return NetworkOutcome.ProtocolError;
    }
}
