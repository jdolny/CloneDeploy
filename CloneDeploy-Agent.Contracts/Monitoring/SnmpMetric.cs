namespace CloneDeploy_Agent.Contracts;

public enum SnmpPreset { Custom, UpsCharge, UpsMinutes, UpsSource, PrinterSupply, PrinterCount, UnifiClients, FortiSessions, HardwareCpu, HardwareMemory, HardwareTemperature, HardwarePower, Template }
public enum SnmpComparison { Observe, Above, Below, Equal, NotEqual }

public sealed class SnmpMetric
{
    public int? TemplateId { get; set; }
    public string? TemplateKey { get; set; }
    public string? RowIndex { get; set; }
    public SnmpPreset Preset { get; set; }
    public string Oid { get; set; } = "";
    public string? CapacityOid { get; set; }
    public string Unit { get; set; } = "";
    public double Multiplier { get; set; } = 1;
    public SnmpComparison Comparison { get; set; }
    public double Threshold { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool FromInventory => Preset is SnmpPreset.HardwareCpu or SnmpPreset.HardwareMemory or SnmpPreset.HardwareTemperature or SnmpPreset.HardwarePower or SnmpPreset.Template;

    public static SnmpMetric Create(SnmpPreset preset)
    {
        var metric = preset switch
        {
            SnmpPreset.HardwareCpu or SnmpPreset.HardwareMemory or SnmpPreset.HardwarePower =>
                new SnmpMetric { Unit = "%", Comparison = SnmpComparison.Above, Threshold = 80 },
            SnmpPreset.HardwareTemperature => new SnmpMetric { Unit = "\u00b0C", Comparison = SnmpComparison.Above, Threshold = 60 },
            SnmpPreset.UpsCharge => new SnmpMetric { Oid = "1.3.6.1.2.1.33.1.2.4.0", Unit = "%", Comparison = SnmpComparison.Below, Threshold = 30 },
            SnmpPreset.UpsMinutes => new SnmpMetric { Oid = "1.3.6.1.2.1.33.1.2.3.0", Unit = "min", Comparison = SnmpComparison.Below, Threshold = 10 },
            SnmpPreset.UpsSource => new SnmpMetric { Oid = "1.3.6.1.2.1.33.1.4.1.0", Comparison = SnmpComparison.Equal, Threshold = 5 },
            SnmpPreset.PrinterSupply => new SnmpMetric { Oid = "1.3.6.1.2.1.43.11.1.1.9.1.1",
                CapacityOid = "1.3.6.1.2.1.43.11.1.1.8.1.1", Unit = "%", Comparison = SnmpComparison.Below, Threshold = 15 },
            SnmpPreset.PrinterCount => new SnmpMetric { Oid = "1.3.6.1.2.1.43.10.2.1.4.1.1" },
            SnmpPreset.UnifiClients => new SnmpMetric { Oid = "1.3.6.1.4.1.41112.1.6.1.2.1.8.1", Unit = "clients" },
            SnmpPreset.FortiSessions => new SnmpMetric { Oid = "1.3.6.1.4.1.12356.101.4.1.8.0", Unit = "sessions" },
            _ => new SnmpMetric()
        };
        metric.Preset = preset;
        return metric;
    }

    public bool Valid() => Enum.IsDefined(Preset) && Enum.IsDefined(Comparison) &&
        (Preset != SnmpPreset.Template || TemplateId is not (null or 0) && TemplateMetric.ValidKey(TemplateKey) &&
            (string.IsNullOrEmpty(RowIndex) || TemplateMetric.ValidIndex(RowIndex))) &&
        (FromInventory ? Oid == "" && string.IsNullOrEmpty(CapacityOid) && Multiplier == 1 : SnmpHardwarePlan.ValidOid(Oid)) &&
        (string.IsNullOrEmpty(CapacityOid) || CapacityOid != Oid && SnmpHardwarePlan.ValidOid(CapacityOid)) &&
        Unit is { Length: <= 16 } && Unit.All(c => char.IsLetterOrDigit(c) || "%°/ ._-".Contains(c)) &&
        Multiplier is >= 1e-9 and <= 1e9 && double.IsFinite(Threshold);

    public double? ConvertReading(double? value, double? capacity)
    {
        if (value == null || !double.IsFinite(value.Value)) return null;
        if (!string.IsNullOrEmpty(CapacityOid))
        {
            if (capacity is not > 0 || !double.IsFinite(capacity.Value) || value < 0 || value > capacity) return null;
            value = value / capacity * 100;
        }
        var result = value.Value * Multiplier;
        return double.IsFinite(result) ? result : null;
    }

    public bool Triggered(double value) => Comparison switch
    {
        SnmpComparison.Above => value > Threshold,
        SnmpComparison.Below => value < Threshold,
        SnmpComparison.Equal => value == Threshold,
        SnmpComparison.NotEqual => value != Threshold,
        _ => false
    };
}
