namespace CloneDeploy_Agent.Contracts;

public sealed record MonitoringReport(Guid Id, int MonitorId, Guid Revision, DateTime ObservedUtc,
    int Count, double Minimum, double Average, double Maximum, MonitorTransition? Transition)
{
    public const int BatchLimit = 64;
    // The first 24-hour window can include both endpoints at the minimum 10-second interval.
    public bool Valid() => Id != Guid.Empty && MonitorId > 0 && Revision != Guid.Empty &&
        ObservedUtc.Kind == DateTimeKind.Utc && Count is >= 1 and <= 8641 &&
        Minimum >= 0 && Minimum <= Average && Average <= Maximum && Maximum <= 100 &&
        (Transition == null || Count == 1 && Minimum == Maximum && Transition.Previous != Transition.Current &&
            (Transition.Previous is not { } previous || Enum.IsDefined(previous)) &&
            (Transition.Current is not { } current || Enum.IsDefined(current)));
}
