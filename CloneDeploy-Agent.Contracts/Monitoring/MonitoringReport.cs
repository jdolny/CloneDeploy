namespace CloneDeploy_Agent.Contracts;

public sealed record MonitoringReport(Guid Id, int MonitorId, Guid Revision, DateTime ObservedUtc,
    int Count, double Minimum, double Average, double Maximum, MonitorTransition? Transition)
{
    public string? Detail { get; init; }
    public string? FileHash { get; init; }
    public const int BatchLimit = 64;
    // The first 24-hour window can include both endpoints at the minimum 10-second interval.
    public bool Valid(bool allowLoad = false) => Id != Guid.Empty && MonitorId > 0 && Revision != Guid.Empty &&
        ObservedUtc.Kind == DateTimeKind.Utc && Count is >= 1 and <= 8641 &&
        Minimum >= 0 && Minimum <= Average && Average <= Maximum && double.IsFinite(Maximum) && (allowLoad || Maximum <= 100) &&
        (Detail == null || Transition != null && Detail.Length <= 512 && !Detail.Any(char.IsControl)) &&
        (FileHash == null || Transition?.Current != null && FileHash.Length == 64 && FileHash.All(Uri.IsHexDigit)) &&
        (Transition == null || Count == 1 && Minimum == Maximum && (Transition.Previous != Transition.Current || FileHash != null) &&
            (Transition.Previous is not { } previous || Enum.IsDefined(previous)) &&
            (Transition.Current is not { } current || Enum.IsDefined(current)));
}
