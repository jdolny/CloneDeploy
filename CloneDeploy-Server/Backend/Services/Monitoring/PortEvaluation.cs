using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Data.Models;

namespace CloneDeploy_Server.Backend.Services;

public sealed record PortOptions
{
    public const int MaxLabelLength = 80;
    public string? Label { get; set; }
    internal string DisplayName(string name) => Bandwidth && !string.IsNullOrWhiteSpace(Label) ? $"{Label} · {name}" : name;
    internal string AlertName(string name, PortCondition condition) => $"{DisplayName(name)} · " + (condition switch
    {
        PortCondition.Down => "Link down",
        PortCondition.Speed => "Link speed changed",
        PortCondition.Errors => "Errors or discards",
        _ => "High utilization"
    });

    public bool Bandwidth { get; set; }
    public bool History { get; set; }
    public bool Down { get; set; }
    public bool Utilization { get; set; }
    public bool Speed { get; set; }
    public bool Errors { get; set; }
    public int IntervalSeconds { get; set; } = 60;
    public int DurationSeconds { get; set; } = 300;
    public int WarningPercent { get; set; } = 75;
    public int CriticalPercent { get; set; } = 90;
    public double? InMbps { get; set; }
    public double? OutMbps { get; set; }
    public long? ExpectedSpeed { get; set; }
    public int ErrorCount { get; set; } = 1;

    public bool Enabled => Bandwidth || Down || Speed || Errors;
    private static bool Capacity(double? value) => value is null or (>= 0.001 and <= 100000000);
    internal bool Valid() => (Label == null || Label.Length <= MaxLabelLength && !Label.Any(char.IsControl)) &&
        IntervalSeconds is >= 30 and <= 3600 && DurationSeconds is >= 0 and <= 86400 &&
        (!History && !Utilization || Bandwidth) && WarningPercent is > 0 and < 100 &&
        CriticalPercent > WarningPercent && CriticalPercent <= 100 && Capacity(InMbps) && Capacity(OutMbps) &&
        ErrorCount > 0 && (!Speed || ExpectedSpeed is > 0);
    internal bool Has(PortCondition condition) => condition switch
    {
        PortCondition.Down => Down, PortCondition.Speed => Speed,
        PortCondition.Utilization => Utilization, PortCondition.Errors => Errors, _ => false
    };
}

internal sealed record PortMetrics(double? InBps, double? OutBps, double? Percent, long? Errors)
{
    private static double? Rate(ulong? before, ulong? after, bool high, double seconds, long? speed)
    {
        if (before == null || after == null) return null;
        // Without a link-speed bound, a 32-bit wrap cannot be distinguished from a reset.
        if (!high && (speed == null || speed * seconds / 8 >= 4294967296d)) return null;
        if (high && after < before) return null;
        var delta = after >= before ? after.Value - before.Value : (1UL << 32) - before.Value + after.Value;
        var rate = delta * 8d / seconds;
        return rate > (speed ?? 4294967295000000L) * 1.1 ? null : rate;
    }

    internal static double? Utilization(PortOptions options, long? speed, double? inbound, double? outbound)
    {
        double? Percent(double? rate, double? mbps) => rate * 100 / (mbps * 1000000 ?? speed);
        var pin = Percent(inbound, options.InMbps);
        var pout = Percent(outbound, options.OutMbps);
        return pin != null && pout != null ? Math.Max(pin.Value, pout.Value) : pin ?? pout;
    }

    internal static PortMetrics Evaluate(PortOptions options, PortReading? prior, PortReading current, double elapsed)
    {
        var empty = new PortMetrics(null, null, null, null);
        if (prior == null || elapsed < 1 || elapsed > options.IntervalSeconds * 2 + 15 ||
            prior.Uptime >= current.Uptime || prior.Discontinuity != current.Discontinuity ||
            prior.SpeedBps != current.SpeedBps || prior.HighCapacity != current.HighCapacity ||
            prior.Admin != InterfaceAdmin.Up || current.Admin != InterfaceAdmin.Up ||
            prior.Oper != InterfaceOper.Up || current.Oper != InterfaceOper.Up) return empty;
        var seconds = (current.Uptime - prior.Uptime) / 100d;
        if (Math.Abs(seconds - elapsed) > Math.Max(5, elapsed * 0.25)) return empty;
        var inbound = Rate(prior.InOctets, current.InOctets, current.HighCapacity, seconds, current.SpeedBps);
        var outbound = Rate(prior.OutOctets, current.OutOctets, current.HighCapacity, seconds, current.SpeedBps);
        var utilization = Utilization(options, current.SpeedBps, inbound, outbound);
        long? errors = null;
        foreach (var (a,b) in new[] { (prior.InErrors, current.InErrors), (prior.OutErrors, current.OutErrors),
                     (prior.InDiscards, current.InDiscards), (prior.OutDiscards, current.OutDiscards) })
        {
            if (a == null || b == null) continue;
            if (b < a) { errors = null; break; }
            errors = (errors ?? 0) + (b.Value - a.Value);
        }
        return new(inbound, outbound, utilization, errors);
    }

    // Null = unavailable. Never recover an active alert from a missing counter.
    internal (bool? Failed, bool Critical, string? Detail) Condition(PortCondition kind,
        PortReading r, PortOptions options) => kind switch
    {
        PortCondition.Down => (r.Admin == InterfaceAdmin.Down ? false :
            r.Admin != InterfaceAdmin.Up ? null : r.Oper switch
            {
                InterfaceOper.Up => false,
                InterfaceOper.Down or InterfaceOper.LowerLayerDown or InterfaceOper.NotPresent => true,
                _ => (bool?)null
            }, true, r.Oper.ToString()),
        PortCondition.Speed => (r.Oper == InterfaceOper.Up && r.SpeedBps != null ? r.SpeedBps != options.ExpectedSpeed : null,
            false, $"{r.SpeedBps} bps"),
        PortCondition.Errors => (Errors.HasValue ? Errors >= options.ErrorCount : null,
            false, $"{Errors} errors or discards"),
        _ => (Percent.HasValue ? Percent >= options.WarningPercent : null,
            Percent >= options.CriticalPercent, $"{Percent:0.#}%")
    };
}
