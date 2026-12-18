namespace CloneDeploy_Agent.Contracts;

public enum MemoryFormula { Percent, UsedFree, UsedTotal, FreeTotal }

public sealed class SnmpHardwarePlan
{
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

    internal static bool ValidOid(string? id) => id != null && id.Length <= 128 &&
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
        return (Cisco || HostResources || Sensors || Vlans || Power || ids.Any(s => !string.IsNullOrEmpty(s))) &&
            Enum.IsDefined(Calculation) && (!CpuIdle || !string.IsNullOrEmpty(CpuOid)) &&
            (Calculation == MemoryFormula.Percent ? string.IsNullOrEmpty(FreeOid) :
                !string.IsNullOrEmpty(MemoryOid) && !string.IsNullOrEmpty(FreeOid) && FreeOid != MemoryOid) &&
            TemperatureFactor is >= 0.000001 and <= 1000 && PowerFactor is >= 0.000001 and <= 1000 &&
            ids.All(id => string.IsNullOrEmpty(id) || ValidOid(id));
    }
}

public sealed record SnmpHardware(double? Cpu, double? Memory, double? Celsius, double? Watts, double? Budget)
{
    public bool NetCpu { get; init; }
    public bool NetMemory { get; init; }
    public bool CalculationsSupported { get; init; }

    // Older probes always interpret two memory OIDs as used and free.
    public SnmpHardware? ForPlan(SnmpHardwarePlan plan)
    {
        var result = CalculationsSupported ? this : this with {
            Cpu = plan.CpuIdle ? null : Cpu,
            Memory = plan.Calculation is MemoryFormula.FreeTotal or MemoryFormula.UsedTotal ? null : Memory
        };
        return result.Valid() ? result : null;
    }

    public bool Valid() => (Cpu ?? Memory ?? Celsius ?? Watts ?? Budget) != null &&
        Cpu is null or >= 0 and <= 100 && Memory is null or >= 0 and <= 100 &&
        Celsius is null or >= -273.15 and <= 1000 && Watts is null or >= 0 and <= 10000000 &&
        Budget is null or > 0 and <= 10000000;
}
