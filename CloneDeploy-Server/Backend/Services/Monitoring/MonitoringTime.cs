using System.Globalization;
using CloneDeploy_Server.Backend.Data.Models;

namespace CloneDeploy_Server.Backend.Services;

internal static class MonitoringTime
{
    // Pickers supply a wall clock value. Preserve the original instant when editing a repeated hour.
    internal static DateTime? StartUtc(DateTime date, TimeSpan time, DateTime? original, TimeZoneInfo zone)
    {
        var local = DateTime.SpecifyKind(date.Date + time, DateTimeKind.Unspecified);
        if (original is DateTime utc && TimeZoneInfo.ConvertTimeFromUtc(utc, zone) == local) return utc;
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local)) return null;
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    internal static string Timestamp(DateTime utc) =>
        utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);

    // Certificate events include a UTC expiry in the stored detail. Format it only for display and delivery.
    internal static string? Detail(MonitorEvent ev)
    {
        var text = ev.Detail;
        if (text == null || ev.Kind is not (AlertEventKind.Opened or AlertEventKind.Escalated or AlertEventKind.Recovered))
            return text;
        if (text.Contains(" matches in ", StringComparison.Ordinal))
            return System.Text.RegularExpressions.Regex.Replace(text, @"\b\d{4}-\d\d-\d\d \d\d:\d\d:\d\dZ\b",
                m => DateTime.TryParseExact(m.Value, "u", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time) ? Timestamp(time) : m.Value);
        const string marker = " days remaining · Expires ";
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return text;
        var start = index + marker.Length;
        const string format = "yyyy-MM-dd HH:mm:ss";
        var end = start + format.Length;
        if (text.Length < end + 4 || !text.AsSpan(end).StartsWith(" UTC", StringComparison.Ordinal) ||
            !DateTime.TryParseExact(text.AsSpan(start, format.Length), format, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var expiry)) return text;
        return text[..start] + Timestamp(expiry) + text[(end + 4)..];
    }
}
