using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

internal static class DatagramChecks
{
    private static readonly SemaphoreSlim Dhcp = new(1);
    internal static async Task<NetworkReply> RunAsync(NetworkRequest request, IPAddress ip, Stopwatch watch, CancellationToken ct)
    {
        NetworkReply Result(NetworkOutcome outcome, ServiceInfo? info = null) =>
            new(request.Id, outcome, watch.Elapsed.TotalMilliseconds, Info: info);
        var settings = request.Settings!;
        var dhcp = request.Type == MonitorType.Dhcp;
        if (dhcp && (ip.AddressFamily != AddressFamily.InterNetwork || !Dhcp.Wait(0))) return Result(NetworkOutcome.Unavailable);
        try
        {
            using var udp = new UdpClient(ip.AddressFamily);
            var endpoint = new IPEndPoint(ip, settings.Port);
            byte[] query;
            if (dhcp)
            {
                using var route = new UdpClient(AddressFamily.InterNetwork);
                route.Connect(endpoint);
                var local = ((IPEndPoint)route.Client.LocalEndPoint!).Address;
                var mac = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
                    n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(local)))?.GetPhysicalAddress().GetAddressBytes();
                if (mac?.Length != 6) return Result(NetworkOutcome.Unavailable);
                udp.Client.ExclusiveAddressUse = true;
                udp.Client.Bind(new IPEndPoint(local, 68));
                query = Inform(local, mac);
            }
            else if (request.Type == MonitorType.Radius) query = StatusServer(request.Access!.Secret);
            else if (request.Type == MonitorType.UdpEcho) query = RandomNumberGenerator.GetBytes(32);
            else
            {
                query = new byte[48];
                query[0] = 0x23;
            }
            udp.Connect(endpoint);
            var sent = DateTimeOffset.UtcNow;
            if (request.Type == MonitorType.Ntp)
                BinaryPrimitives.WriteUInt64BigEndian(query.AsSpan(40), Timestamp(sent));
            await udp.SendAsync(query, ct);
            var response = (await udp.ReceiveAsync(ct)).Buffer;
            if (request.Type == MonitorType.Ntp)
            {
                var info = Clock(query, response, DateTimeOffset.UtcNow);
                if (info == null) return Result(NetworkOutcome.ProtocolError);
                return Result(Math.Abs(info.OffsetMilliseconds!.Value) > settings.MaxOffsetMilliseconds
                    ? NetworkOutcome.ClockSkew : NetworkOutcome.Available, info);
            }
            if (dhcp) return Result(IsAck(query, response) ? NetworkOutcome.Available : NetworkOutcome.ProtocolError);
            if (request.Type == MonitorType.Radius)
                return Result(ValidRadius(query, response, request.Access!.Secret) ? NetworkOutcome.Available : NetworkOutcome.ProtocolError);
            return Result(query.AsSpan().SequenceEqual(response) ? NetworkOutcome.Available : NetworkOutcome.ProtocolError);
        }
        catch (SocketException e) when (e.SocketErrorCode is SocketError.AccessDenied or SocketError.AddressAlreadyInUse)
        { return Result(NetworkOutcome.Unavailable); }
        finally { if (dhcp) Dhcp.Release(); }
    }

    private static ulong Timestamp(DateTimeOffset utc) =>
        ((ulong)(utc.ToUnixTimeSeconds() + 2208988800L) << 32) |
        ((ulong)(utc.Ticks % TimeSpan.TicksPerSecond) << 32) / TimeSpan.TicksPerSecond;

    internal static ServiceInfo? Clock(byte[] request, byte[] response, DateTimeOffset received)
    {
        if (response.Length < 48 || (response[0] & 7) != 4 || (response[0] >> 6) == 3 ||
            ((response[0] >> 3) & 7) is not (3 or 4) || response[1] is 0 or > 15 ||
            !response.AsSpan(24, 8).SequenceEqual(request.AsSpan(40, 8))) return null;
        var t1 = BinaryPrimitives.ReadUInt64BigEndian(request.AsSpan(40));
        var t2 = BinaryPrimitives.ReadUInt64BigEndian(response.AsSpan(32));
        var t3 = BinaryPrimitives.ReadUInt64BigEndian(response.AsSpan(40));
        if (t2 == 0 || t3 == 0 || unchecked((long)(t3 - t2)) < 0) return null;
        double Delta(ulong x, ulong y) => unchecked((long)(x - y)) * (1000d / 4294967296d);
        return new(OffsetMilliseconds: (Delta(t2, t1) + Delta(t3, Timestamp(received))) / 2, Stratum: response[1]);
    }

    // Unicast DHCPINFORM for an already configured address. Never request or apply a lease.
    internal static byte[] Inform(IPAddress local, byte[] mac)
    {
        var packet = new byte[300];
        packet[0] = 1; packet[1] = 1; packet[2] = 6;
        RandomNumberGenerator.Fill(packet.AsSpan(4, 4));
        local.GetAddressBytes().CopyTo(packet, 12);
        mac.CopyTo(packet, 28);
        new byte[] { 99, 130, 83, 99, 53, 1, 8, 55, 3, 1, 3, 6, 255 }.CopyTo(packet, 236);
        return packet;
    }

    internal static bool IsAck(byte[] request, byte[] reply)
    {
        if (reply.Length < 243 || reply[0] != 2 || !reply.AsSpan(4, 4).SequenceEqual(request.AsSpan(4, 4)) ||
            !reply.AsSpan(236, 4).SequenceEqual(request.AsSpan(236, 4))) return false;
        for (int pos = 240; pos < reply.Length;)
        {
            int type = reply[pos++];
            if (type == 0) continue;
            if (type == 255 || pos >= reply.Length) break;
            int size = reply[pos++];
            if (pos + size > reply.Length) break;
            if (type == 53) return size == 1 && reply[pos] == 5;
            pos += size;
        }
        return false;
    }

    // RFC 5997 Status-Server with the mandatory Message-Authenticator. No user login.
    internal static byte[] StatusServer(string secret)
    {
        var packet = new byte[38];
        packet[0] = 12;
        packet[1] = (byte)RandomNumberGenerator.GetInt32(256);
        packet[3] = 38;
        RandomNumberGenerator.Fill(packet.AsSpan(4, 16));
        packet[20] = 80; packet[21] = 18;
        HMACMD5.HashData(Encoding.UTF8.GetBytes(secret), packet).CopyTo(packet, 22);
        return packet;
    }

    internal static bool ValidRadius(byte[] request, byte[] reply, string secret)
    {
        if (reply.Length is < 20 or > 4096 || reply[0] is not (2 or 5) || reply[1] != request[1] ||
            BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(2)) != reply.Length) return false;
        var key = Encoding.UTF8.GetBytes(secret);
        var message = reply.ToArray();
        request.AsSpan(4, 16).CopyTo(message.AsSpan(4));
        if (!CryptographicOperations.FixedTimeEquals(MD5.HashData(message.Concat(key).ToArray()), reply.AsSpan(4, 16))) return false;
        for (int i = 20; i < message.Length;)
        {
            if (i + 2 > message.Length || message[i+1] < 2 || i + message[i+1] > message.Length) return false;
            if (message[i] == 80)
            {
                if (message[i+1] != 18) return false;
                message.AsSpan(i+2, 16).Clear();
                if (!CryptographicOperations.FixedTimeEquals(HMACMD5.HashData(key, message), reply.AsSpan(i+2, 16))) return false;
            }
            i += message[i+1];
        }
        return true;
    }
}
