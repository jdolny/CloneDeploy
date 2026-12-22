namespace CloneDeploy_Agent.Contracts;

public sealed record LivePerformanceRequest(Guid RequestId, Guid DeviceGuid, DateTimeOffset ExpiresAtUtc);
public sealed record LivePerformanceReply(Guid RequestId, double? Cpu, double? Memory, double? Disk, double? Network)
{
    public bool Valid(Guid requestId) => requestId == RequestId && requestId != Guid.Empty &&
        ValidPercent(Cpu) && ValidPercent(Memory) && ValidPercent(Disk) && ValidPercent(Network);
    private static bool ValidPercent(double? value) => value is null or >= 0 and <= 100;
}
