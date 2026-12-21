namespace CloneDeploy_Agent.Contracts;

public enum MemoryFormula { Percent, UsedFree, UsedTotal, FreeTotal }

public sealed class SnmpHardwarePlan
{
    public List<TemplateMetric> Metrics { get; set; } = [];
    public string Category { get; set; } = "General";
    public string? MatchDescription { get; set; }
    public string? MatchObjectId { get; set; }
    public bool Matches(SnmpSystemInfo info) =>
        !string.IsNullOrWhiteSpace(MatchObjectId) && (info.ObjectId == MatchObjectId ||
            info.ObjectId?.StartsWith(MatchObjectId + ".", StringComparison.Ordinal) == true) ||
        !string.IsNullOrWhiteSpace(MatchDescription) && info.Description?.Contains(MatchDescription, StringComparison.OrdinalIgnoreCase) == true;

    public bool Cisco { get; set; }
    public bool HostResources { get; set; }
    public bool Sensors { get; set; }
    public bool Vlans { get; set; }
    public bool Power { get; set; }
    public const string Idle = "1.3.6.1.4.1.2021.11.11.0";
    public const string FreeRam = "1.3.6.1.4.1.2021.4.6.0";
    public const string TotalRam = "1.3.6.1.4.1.2021.4.5.0";

    public bool CpuIdle { get; set; }
    public MemoryFormula? Formula { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public MemoryFormula Calculation => Formula ?? (string.IsNullOrEmpty(FreeOid) ? MemoryFormula.Percent : MemoryFormula.UsedFree);
    public string? VlanColumn { get; set; }
    public bool BridgeIndexed { get; set; }
    public string? CpuOid { get; set; }
    public string? MemoryOid { get; set; }
    public string? FreeOid { get; set; }
    public string? TemperatureOid { get; set; }
    public double TemperatureFactor { get; set; } = 1;
    public string? PortPowerColumn { get; set; }
    public double PowerFactor { get; set; } = 1;

    public static bool ValidOid(string? id) => id != null && id.Length <= 128 &&
                (id.StartsWith("1.3.6.1.2.1.", StringComparison.Ordinal) || id.StartsWith("1.3.6.1.4.1.", StringComparison.Ordinal)) &&
                id.Split('.').All(n => n.Length > 0 && (n.Length == 1 || n[0] != '0') && n.All(char.IsAsciiDigit) && int.TryParse(n, out _));

    public static double? MemoryPercent(MemoryFormula formula, double? first, double? second)
    {
        if (first is not >= 0 || !double.IsFinite(first.Value)) return null;
        if (formula == MemoryFormula.Percent) return first <= 100 ? first : null;
        if (second is not >= 0 || !double.IsFinite(second.Value)) return null;
        var total = formula == MemoryFormula.UsedFree ? first.Value + second.Value : second.Value;
        if (total <= 0 || !double.IsFinite(total) || first > total) return null;
        var percent = first.Value / total * 100;
        return formula == MemoryFormula.FreeTotal ? 100 - percent : percent;
    }

    public bool Valid()
    {
        string?[] ids = [CpuOid, MemoryOid, FreeOid, TemperatureOid, PortPowerColumn, VlanColumn];
        return TemplateMetric.Text(Category, 48) && (string.IsNullOrEmpty(MatchDescription) || TemplateMetric.Text(MatchDescription, 100)) &&
            (string.IsNullOrEmpty(MatchObjectId) || ValidOid(MatchObjectId)) &&
            Metrics is { Count: <= 48 } && Metrics.All(m => m != null && m.Valid()) &&
            Metrics.All(m => m.Source switch
            {
                MetricSource.Cpu => HostResources || !string.IsNullOrEmpty(CpuOid),
                MetricSource.Memory => HostResources || !string.IsNullOrEmpty(MemoryOid),
                MetricSource.Temperature => Sensors || !string.IsNullOrEmpty(TemperatureOid),
                MetricSource.Power or MetricSource.Budget => Power,
                _ => true
            }) &&
            Metrics.Select(m => m.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Metrics.Count &&
            Metrics.Count(m => m.Source == MetricSource.Column) <= 8 &&
            (Metrics.Count > 0 || Cisco || HostResources || Sensors || Vlans || Power || ids.Any(s => !string.IsNullOrEmpty(s))) &&
            Enum.IsDefined(Calculation) && (!CpuIdle || !string.IsNullOrEmpty(CpuOid)) &&
            (Calculation == MemoryFormula.Percent ? string.IsNullOrEmpty(FreeOid) :
                !string.IsNullOrEmpty(MemoryOid) && !string.IsNullOrEmpty(FreeOid) && FreeOid != MemoryOid) &&
            TemperatureFactor is >= 0.000001 and <= 1000 && PowerFactor is >= 0.000001 and <= 1000 &&
            ids.All(id => string.IsNullOrEmpty(id) || ValidOid(id));
    }
}

public sealed record SnmpHardware(double? Cpu, double? Memory, double? Celsius, double? Watts, double? Budget)
{
    public bool Truncated { get; init; }
    public DateTime? RetryMissingUtc { get; init; }
    public TemplateReading[] Readings { get; init; } = [];
    public bool NetCpu { get; init; }
    public bool NetMemory { get; init; }
    public bool CalculationsSupported { get; init; }

    // Older probes always interpret two memory OIDs as used and free.
    public SnmpHardware? ForPlan(SnmpHardwarePlan plan, SnmpHardware? previous = null, double seconds = 0)
    {
        var readings = new List<TemplateReading>();
        var seen = new HashSet<string>();
        foreach (var metric in plan.Metrics)
        {
            double? standard = metric.Source switch
            {
                MetricSource.Cpu => Cpu, MetricSource.Memory => Memory, MetricSource.Temperature => Celsius,
                MetricSource.Power => Watts, MetricSource.Budget => Budget, _ => null
            };
            IEnumerable<TemplateReading> samples = standard.HasValue ? [new(metric.Key, standard.Value)] :
                metric.Source is MetricSource.Column or MetricSource.Scalar && Readings is { Length: <= 256 }
                    ? Readings.Where(r => r != null && r.Key == metric.Key) : [];
            foreach (var r in samples)
            {
                if (readings.Count >= 256 || (r.Index != null) != metric.Indexed || r.Index != null && !TemplateMetric.ValidIndex(r.Index) ||
                    !double.IsFinite(r.Raw) || r.Capacity is double cap && !double.IsFinite(cap) ||
                    r.Label != null && !TemplateMetric.Text(r.Label, 80) || !seen.Add(r.Identity)) continue;
                var prior = previous?.Readings.FirstOrDefault(p => p.Identity == r.Identity && p.Label == r.Label);
                readings.Add(r with { Value = metric.Calculate(r.Raw, r.Capacity, prior?.Raw, seconds) });
            }
        }
        var clean = this with { Readings = readings.ToArray(), RetryMissingUtc = null };
        var result = CalculationsSupported ? clean : clean with {
            Cpu = plan.CpuIdle ? null : Cpu,
            Memory = plan.Calculation is MemoryFormula.FreeTotal or MemoryFormula.UsedTotal ? null : Memory
        };
        return result.Valid() ? result : null;
    }

    public bool Valid() => ((Cpu ?? Memory ?? Celsius ?? Watts ?? Budget) != null || Readings is { Length: > 0 and <= 256 }) &&
        Cpu is null or >= 0 and <= 100 && Memory is null or >= 0 and <= 100 &&
        Celsius is null or >= -273.15 and <= 1000 && Watts is null or >= 0 and <= 10000000 &&
        Budget is null or > 0 and <= 10000000;
}
