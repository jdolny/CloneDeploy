using System.Globalization;
using System.Text.Json.Serialization;

namespace CloneDeploy_Agent.Contracts;

public enum MetricCalculation { Raw, Percentage, Remaining, UsedFree, Rate, Average, Minimum, Maximum }
public enum MetricSource { Scalar, Column, Cpu, Memory, Temperature, Power, Budget }

public sealed class TemplateMetric
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Group { get; set; } = "System";
    public MetricSource Source { get; set; }
    public MetricCalculation Calculation { get; set; }
    public string Oid { get; set; } = "";
    public string? CapacityOid { get; set; }
    public string? LabelOid { get; set; }
    public string Unit { get; set; } = "";
    public double Multiplier { get; set; } = 1;
    public int Precision { get; set; } = 1;
    public bool Overview { get; set; } = true;
    public bool History { get; set; }
    public Dictionary<int, string> Labels { get; set; } = [];
    [JsonIgnore] public bool Ratio => Calculation is MetricCalculation.Percentage or MetricCalculation.Remaining or MetricCalculation.UsedFree;
    [JsonIgnore] public bool Aggregate => Calculation is MetricCalculation.Average or MetricCalculation.Minimum or MetricCalculation.Maximum;
    [JsonIgnore] public bool Indexed => Source == MetricSource.Column && !Aggregate;

    public static bool Text(string? text, int max) => !string.IsNullOrWhiteSpace(text) && text.Length <= max && !text.Any(char.IsControl);
    public static bool ValidIndex(string? index) => index is { Length: > 0 and <= 96 } &&
        index.Split('.').All(n => n.Length > 0 && n.All(char.IsAsciiDigit) && int.TryParse(n, out _));
    public static bool ValidKey(string? key) => Text(key, 48) && key!.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static bool Column(string? oid) => string.IsNullOrEmpty(oid) || new SnmpBrowse(oid).Valid();
    public bool Valid() => ValidKey(Key) && Text(Name, 80) && Text(Group, 48) &&
        Enum.IsDefined(Source) && Enum.IsDefined(Calculation) && Unit is { Length: <= 16 } && !Unit.Any(char.IsControl) &&
        Precision is >= 0 and <= 6 && Multiplier is >= 1e-9 and <= 1e9 &&
        Labels is { Count: <= 32 } && Labels.Values.All(label => Text(label, 64)) &&
        (Source is MetricSource.Scalar or MetricSource.Column ? SnmpHardwarePlan.ValidOid(Oid) :
            Calculation == MetricCalculation.Raw && string.IsNullOrEmpty(Oid)) &&
        (Source != MetricSource.Column || Column(Oid) && Column(CapacityOid) && Column(LabelOid)) &&
        (!Aggregate || Source == MetricSource.Column) &&
        (Ratio ? SnmpHardwarePlan.ValidOid(CapacityOid) && CapacityOid != Oid : string.IsNullOrEmpty(CapacityOid)) &&
        (string.IsNullOrEmpty(LabelOid) || Indexed && SnmpHardwarePlan.ValidOid(LabelOid));

    public double? Calculate(double? first, double? second = null, double? previous = null, double seconds = 0)
    {
        if (first is not double n || !double.IsFinite(n)) return null;
        double? value = Calculation switch
        {
            MetricCalculation.Percentage => SnmpHardwarePlan.MemoryPercent(MemoryFormula.UsedTotal, n, second),
            MetricCalculation.Remaining => SnmpHardwarePlan.MemoryPercent(MemoryFormula.FreeTotal, n, second),
            MetricCalculation.UsedFree => SnmpHardwarePlan.MemoryPercent(MemoryFormula.UsedFree, n, second),
            MetricCalculation.Rate => seconds > 0 && previous >= 0 && n >= previous ? (n - previous) / seconds : null,
            _ => n
        };
        return value * Multiplier is double scaled && double.IsFinite(scaled) ? scaled : null;
    }

    public string Format(double? value) => value is not double n ? "—" :
        n == (int)n && Labels.TryGetValue((int)n, out var label) ? label :
        $"{n.ToString(Precision == 0 ? "0" : "0." + new string('#', Precision), CultureInfo.CurrentCulture)} {Unit}".TrimEnd();
}

public sealed record TemplateReading(string Key, double Raw, double? Capacity = null, string? Index = null, string? Label = null)
{
    public double? Value { get; init; }
    [JsonIgnore] public string Identity => Index != null ? $"{Key}.{Index}" : Key;
    public string Title(TemplateMetric metric) => Index == null ? metric.Name : $"{metric.Name} · {Label ?? Index}";
}
