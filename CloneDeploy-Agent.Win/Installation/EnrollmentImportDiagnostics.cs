using System.Diagnostics;
using System.Text.RegularExpressions;

namespace CloneDeploy_Agent;

internal static class EnrollmentImportDiagnostics
{
    internal const string EventSource = "CloneDeploy Agent Enrollment";

    internal static string Describe(Exception exception)
        // Never read or print enrollment contents. Also redact provisioning-key-shaped
        // values should a downstream exception ever include one.
        => Regex.Replace($"Enrollment import failed. {exception}",
            @"\b[0-9a-fA-F]{64}\b", "[redacted]");

    internal static void Report(Exception exception)
    {
        var message = Describe(exception);
        Console.Error.WriteLine(message);
        var options = new AgentOptions
        {
            StateDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CloneDeploy", "Agent")
        };
        // MSI executable custom actions do not reliably expose stderr. Persist an
        // independent event even when unsafe state-directory ACLs prevent file logging.
        try
        {
            if (!EventLog.SourceExists(EventSource))
                EventLog.CreateEventSource(EventSource, "Application");
            EventLog.WriteEntry(EventSource, message.Length > 30000 ? message[..30000] : message,
                EventLogEntryType.Error, 1001);
        }
        catch (Exception loggingError)
        {
            Console.Error.WriteLine($"Could not write the enrollment failure to the Windows Application event log: {loggingError.Message}");
        }
        try
        {
            using var log = new AgentFileLoggerProvider(options);
            log.CreateLogger("EnrollmentImport").LogError("{EnrollmentFailure}", message);
        }
        catch (Exception loggingError)
        {
            Console.Error.WriteLine($"Could not write the enrollment failure to agent.log: {loggingError.Message}");
        }
        Console.Error.WriteLine($"Check Windows Logs > Application, source '{EventSource}', event 1001, or '{Path.Combine(AgentDiagnosticLogs.DirectoryFor(options.StateDirectory), "agent.log")}' when file logging is available.");
    }
}
