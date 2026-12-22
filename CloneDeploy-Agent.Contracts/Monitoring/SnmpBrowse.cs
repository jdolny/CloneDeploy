namespace CloneDeploy_Agent.Contracts;

// A page is bounded by bindings examined, even if the branch contains non-numeric objects.
public sealed record SnmpBrowse(string Root, string? After = null)
{
    public const int Limit = 128;
    public static readonly IReadOnlyDictionary<string, string> Branches = new Dictionary<string, string>
    {
        ["1.3.6.1.4.1.12325.1.200.1"] = "BEGEMOT-PF-MIB · packet filter and states",
        ["1.3.6.1.4.1.2021.10.1.5"] = "UCD-SNMP-MIB · load average",
        ["1.3.6.1.4.1.12356.101.4.1"] = "FortiGate · system",
        ["1.3.6.1.4.1.8741.1.3.1"] = "SonicWall · firewall",
        ["1.3.6.1.4.1.9.9.147.1.2.2.2.1.5"] = "Cisco ASA · connection statistics",
        ["1.3.6.1.4.1.318.1.1.1.2"] = "APC · battery",
        ["1.3.6.1.4.1.3808.1.1.1.2"] = "CyberPower · battery",
        ["1.3.6.1.4.1.6574.1"] = "Synology · system",
        ["1.3.6.1.4.1.24681.1.3"] = "QNAP · system",
        ["1.3.6.1.4.1.2021.4"] = "UCD-SNMP-MIB · memory",
        ["1.3.6.1.4.1.2021.11"] = "UCD-SNMP-MIB · CPU",
        ["1.3.6.1.4.1.2021.13.16.2.1.3"] = "LM-SENSORS-MIB · lmTempSensorsValue",
        ["1.3.6.1.2.1.25.3.3.1.2"] = "HOST-RESOURCES-MIB · hrProcessorLoad",
        ["1.3.6.1.2.1.25.2.3.1"] = "HOST-RESOURCES-MIB · hrStorageEntry",
        ["1.3.6.1.2.1.99.1.1.1"] = "ENTITY-SENSOR-MIB · entPhySensorEntry",
        ["1.3.6.1.2.1.17.7.1.4.5.1.1"] = "Q-BRIDGE-MIB · dot1qPvid",
        ["1.3.6.1.2.1.17.1.4.1.2"] = "BRIDGE-MIB · dot1dBasePortIfIndex",
        ["1.3.6.1.2.1.105.1"] = "POWER-ETHERNET-MIB · PoE",
        ["1.3.6.1.4.1.9.9.68.1.2.2.1.2"] = "CISCO-VLAN-MEMBERSHIP-MIB · vmVlan",
        ["1.3.6.1.4.1.9.9.13.1.3.1.3"] = "CISCO-ENVMON-MIB · temperature",
        ["1.3.6.1.4.1.9.9.109.1.1.1.1.8"] = "CISCO-PROCESS-MIB · CPU",
        ["1.3.6.1.4.1.9.9.48.1.1.1"] = "CISCO-MEMORY-POOL-MIB",
        ["1.3.6.1.4.1.41112.1.6"] = "UBNT-UniFi-MIB · ubntUniFi",
        ["1.3.6.1.2.1.33.1"] = "UPS-MIB",
        ["1.3.6.1.2.1.43.11.1.1"] = "Printer-MIB · supplies"
    };

    public bool Valid() => SnmpHardwarePlan.ValidOid(Root) &&
        (Branches.ContainsKey(Root) || Root.Count(c => c == '.') >= 10) &&
        (After == null || Contains(After));
    public bool Contains(string oid) => SnmpHardwarePlan.ValidOid(oid) &&
        oid.StartsWith(Root + ".", StringComparison.Ordinal);

    public static int Compare(string a, string b)
    {
        var left = a.Split('.');
        var right = b.Split('.');
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            var difference = int.Parse(left[i]).CompareTo(int.Parse(right[i]));
            if (difference != 0) return difference;
        }
        return left.Length.CompareTo(right.Length);
    }
}

public sealed record SnmpCell(string Oid, double Value);
public sealed record SnmpPage(SnmpCell[] Cells, string? Next)
{
    public bool Valid(SnmpBrowse request)
    {
        if (!request.Valid() || Cells is not { Length: <= SnmpBrowse.Limit }) return false;
        var last = request.After ?? request.Root;
        foreach (var cell in Cells)
        {
            if (cell == null || !request.Contains(cell.Oid) || !double.IsFinite(cell.Value) ||
                SnmpBrowse.Compare(cell.Oid, last) <= 0) return false;
            last = cell.Oid;
        }
        return Next == null || request.Contains(Next) && SnmpBrowse.Compare(Next, last) >= 0 &&
            SnmpBrowse.Compare(Next, request.After ?? request.Root) > 0;
    }
}
