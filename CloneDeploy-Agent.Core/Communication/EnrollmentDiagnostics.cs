using System.Text.Json;
using CloneDeploy_Agent.Contracts;

namespace CloneDeploy_Agent;

internal static class EnrollmentDiagnostics
{
    // The enrollment endpoint returns ProblemDetails. Never log arbitrary server or proxy text.
    internal static async Task<string> ConflictAsync(HttpContent content, bool reset, CancellationToken ct)
    {
        var reason = "This identity conflicts with a server record. Check the server enrollment log for details.";
        if (content.Headers.ContentLength is > 0 and <= 4096)
        {
            try
            {
                using var problem = JsonDocument.Parse(await content.ReadAsByteArrayAsync(ct));
                var root = problem.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("detail", out var detail) &&
                    detail.ValueKind == JsonValueKind.String && EnrollmentConflict.IsKnown(detail.GetString()))
                    reason = detail.GetString()!;
            }
            catch (JsonException) { /* A proxy can return HTML or a malformed response. */ }
        }

        return reset
            ? $"Enrollment reset returned HTTP 409. {reason} The agent will retain its identity and retry."
            : $"Enrollment returned HTTP 409. {reason} Requesting enrollment recovery.";
    }
}
