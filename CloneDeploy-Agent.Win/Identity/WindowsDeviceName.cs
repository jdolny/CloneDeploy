using System.Runtime.InteropServices;
using System.Text;

namespace CloneDeploy_Agent;

/// <summary>The local host label for reporting. Account and domain operations still use the NetBIOS name.</summary>
public static class WindowsDeviceName
{
    private const int ComputerNamePhysicalDnsHostname = 5;

    public static string Read()
    {
        var size = AgentOptions.MaximumDeviceNameLength + 1;
        var buffer = new StringBuilder(size);
        var dnsName = GetComputerNameEx(ComputerNamePhysicalDnsHostname, buffer, ref size)
            ? buffer.ToString() : null;
        return Select(dnsName, Environment.MachineName);
    }

    internal static string Select(string? dnsName, string netBiosName)
    {
        // Preserve existing spelling for ordinary names and never report a domain suffix.
        if (string.IsNullOrWhiteSpace(dnsName) || dnsName.Length > AgentOptions.MaximumDeviceNameLength ||
            dnsName.Contains('.') || dnsName.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ||
            dnsName.Equals(netBiosName, StringComparison.OrdinalIgnoreCase))
            return netBiosName;
        return dnsName;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetComputerNameExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetComputerNameEx(int type, StringBuilder buffer, ref int size);
}
