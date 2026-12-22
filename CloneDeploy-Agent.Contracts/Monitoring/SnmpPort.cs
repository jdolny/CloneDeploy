namespace CloneDeploy_Agent.Contracts;

public sealed record PortRequest(int Index, bool Bandwidth, bool Errors);

public sealed record PortReading(int Index, string? Name, int Type, InterfaceAdmin Admin, InterfaceOper Oper,
    long? SpeedBps, uint Uptime, uint? Discontinuity, ulong? InOctets, ulong? OutOctets, bool HighCapacity,
    uint? InErrors, uint? OutErrors, uint? InDiscards, uint? OutDiscards)
{
    public bool Valid() => Index > 0 && Type >= 0 && Name is not { Length: > 128 } && Name?.Any(char.IsControl) != true &&
        Enum.IsDefined(Admin) && Enum.IsDefined(Oper) && SpeedBps is null or (> 0 and <= 4294967295000000L) &&
        (HighCapacity || (InOctets is null or <= uint.MaxValue && OutOctets is null or <= uint.MaxValue));
}
