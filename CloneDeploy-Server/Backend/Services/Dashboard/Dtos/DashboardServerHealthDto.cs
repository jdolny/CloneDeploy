namespace CloneDeploy_Server.Backend.Services;

public sealed record DashboardServerVolumeDto(string Drive, int FreeGB, int FreePercent);
public sealed record DashboardServerHealthDto(int Id, string Name, DateTime? LastCheckin,
    DateTime? LastInventory, DateTime? LastUpdateInventory, bool UpdateScanSucceeded,
    bool? RebootRequired, int? MissingUpdates, int VolumeCount, List<DashboardServerVolumeDto> LowVolumes)
{
    public bool InventoryStale(DateTime asOf) => LastInventory is null || LastInventory < asOf.AddDays(-7);
    public bool UpdatesUnknown(DateTime asOf) => !UpdateScanSucceeded || LastUpdateInventory is null ||
        LastUpdateInventory < asOf.AddDays(-7);
}
