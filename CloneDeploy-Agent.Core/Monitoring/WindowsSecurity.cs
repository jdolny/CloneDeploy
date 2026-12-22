using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent.Monitoring;

[SupportedOSPlatform("windows")]
internal static class WindowsSecurity
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Member
    {
        public nint Sid;
        public int Use;
        public nint Name;
    }

    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetLocalGroupGetMembers(string? server, string group, int level, out nint buffer,
        int size, out int read, out int total, ref nint resume);
    [DllImport("Netapi32.dll")]
    private static extern int NetApiBufferFree(nint buffer);

    internal static string[] Group(string name)
    {
        var members = new List<string>();
        nint resume = 0;
        while (true)
        {
            var status = NetLocalGroupGetMembers(null, name, 2, out var data, -1, out var read, out _, ref resume);
            try
            {
                if (status is not (0 or 234)) throw new Win32Exception(status);
                for (int i = 0; i < read; i++)
                {
                    var entry = Marshal.PtrToStructure<Member>(data + i * Marshal.SizeOf<Member>());
                    var sid = new SecurityIdentifier(entry.Sid).Value;
                    members.Add($"{Marshal.PtrToStringUni(entry.Name)} ({sid})");
                }
            }
            finally { if (data != 0) NetApiBufferFree(data); }
            if (status == 0) return members.ToArray();
        }
    }

    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint EvtQuery(nint session, string path, string query, int flags);
    [DllImport("wevtapi.dll", SetLastError = true)]
    private static extern bool EvtNext(nint query, int size, [Out] nint[] results, int timeout, int flags, out int returned);
    [DllImport("wevtapi.dll")]
    private static extern bool EvtClose(nint handle);

    internal static int Failures(OccurrenceSettings settings, CancellationToken ct) =>
        CountEvents("Security", 4625, settings, ct);

    [DllImport("wevtapi.dll", SetLastError = true)]
    private static extern bool EvtRender(nint context, nint handle, int flags, int size, [Out] byte[]? buffer,
        out int used, out int properties);

    private static Dictionary<string, string> EventFields(nint handle)
    {
        EvtRender(0, handle, 1, 0, null, out var size, out _);
        if (size is <= 0 or > 1048576) throw new InvalidDataException();
        var buffer = new byte[size];
        if (!EvtRender(0, handle, 1, size, buffer, out var used, out _)) throw new Win32Exception();
        var xml = System.Xml.Linq.XElement.Parse(System.Text.Encoding.Unicode.GetString(buffer, 0, used).TrimEnd('\0'));
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var data in xml.Descendants().Where(x => x.Name.LocalName == "Data"))
            if ((string?)data.Attribute("Name") is { } name) fields[name] = data.Value;
        var time = xml.Descendants().FirstOrDefault(x => x.Name.LocalName == "TimeCreated");
        if ((string?)time?.Attribute("SystemTime") is { } timestamp) fields["@timestamp"] = timestamp;
        return fields;
    }

    internal static int CountEvents(string channel, int eventId, OccurrenceSettings settings, CancellationToken ct,
        Action<Dictionary<string, string>>? consume = null)
    {
        // Basic counts use handles only. Detection rules inspect selected fields locally.
        const int channelPath = 1, reverse = 0x200, noMoreItems = 259;
        var filter = $"*[System[EventID={eventId} and TimeCreated[timediff(@SystemTime) <= {settings.WindowMinutes * 60000}]]]";
        var query = EvtQuery(0, channel, filter, channelPath | reverse);
        if (query == 0) throw new Win32Exception();
        try
        {
            int count = 0;
            var events = new nint[64];
            while (consume != null || count < settings.Count)
            {
                ct.ThrowIfCancellationRequested();
                if (!EvtNext(query, events.Length, events, 5000, 0, out int returned))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == noMoreItems) break;
                    throw new Win32Exception(error);
                }
                try
                {
                    if (consume != null)
                        for (int i = 0; i < returned; i++) consume(EventFields(events[i]));
                }
                finally { for (int i = 0; i < returned; i++) EvtClose(events[i]); }
                count += returned;
            }
            return count;
        }
        finally { EvtClose(query); }
    }

    private static readonly (int Id, string Name)[] Profiles = [(1, "Domain"), (2, "Private"), (4, "Public")];

    private static dynamic Policy() => Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!)!;

    internal static string? Disabled()
    {
        dynamic policy = Policy();
        try
        {
            int active = policy.CurrentProfileTypes;
            if ((active & 7) == 0) throw new InvalidDataException("No active Windows Firewall profile.");
            var disabled = new List<string>();
            foreach (var (id, name) in Profiles)
                if ((active & id) != 0 && !(bool)policy.FirewallEnabled[id]) disabled.Add(name);
            return disabled.Count == 0 ? null : $"Firewall disabled on {string.Join(", ", disabled)}";
        }
        finally { Marshal.ReleaseComObject(policy); }
    }

    internal static string[] Rules(CancellationToken ct)
    {
        dynamic policy = Policy();
        try
        {
            var entries = new List<string>();
            foreach (var (id, name) in Profiles)
                entries.Add($"{name}/{policy.DefaultInboundAction[id]}/{policy.DefaultOutboundAction[id]}/{policy.BlockAllInboundTraffic[id]}");
            dynamic rules = policy.Rules;
            try
            {
                foreach (dynamic r in rules)
                {
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        int protocol = r.Protocol;
                        entries.Add(JsonSerializer.Serialize(new object?[] { r.Name, r.Enabled, r.Action, r.Direction,
                            r.Profiles, protocol, r.ApplicationName, r.ServiceName, r.LocalAddresses, r.RemoteAddresses,
                            protocol is 6 or 17 ? r.LocalPorts : null, protocol is 6 or 17 ? r.RemotePorts : null,
                            protocol is 1 or 58 ? r.IcmpTypesAndCodes : null, r.EdgeTraversal, r.InterfaceTypes, r.Interfaces }));
                    }
                    finally { Marshal.ReleaseComObject(r); }
                }
            }
            finally { Marshal.ReleaseComObject(rules); }
            return entries.ToArray();
        }
        finally { Marshal.ReleaseComObject(policy); }
    }
}
