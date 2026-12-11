using System.Globalization;
using Serilog.Core;
using Serilog.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Constants = CloneDeploy_Server.Backend.Common.Constants;

namespace CloneDeploy_Server.Backend.Services;

public sealed record ServerLogEntry(long Id, DateTimeOffset Time, LogEventLevel Level, string Message);

// A bounded live view of the configured Serilog stream; persistent sinks are unchanged.
public sealed class ServerLogBuffer : ILogEventSink
{
    private readonly object gate = new();
    private readonly Queue<ServerLogEntry> entries = new();
    private long sequence;
    public void Emit(LogEvent logEvent)
    {
        var message = logEvent.RenderMessage(CultureInfo.InvariantCulture);
        if (logEvent.Exception is not null) message += Environment.NewLine + logEvent.Exception;
        if (message.Length > 8192) message = message[..8192] + "…";
        lock (gate)
        {
            entries.Enqueue(new(++sequence, logEvent.Timestamp.ToUniversalTime(), logEvent.Level, message));
            while (entries.Count > 500) entries.Dequeue();
        }
    }
    public ServerLogEntry[] Snapshot() { lock (gate) return entries.ToArray(); }
}

public sealed class ServerLogViewerService(ServerLogBuffer buffer, AuthenticationStateProvider authentication,
    IAuthorizationService authorization)
{
    public async Task<ServerLogEntry[]?> ReadAsync()
    {
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        return user.Identity?.IsAuthenticated == true &&
            (await authorization.AuthorizeAsync(user, Constants.Permissions.AdminOnly)).Succeeded
            ? buffer.Snapshot() : null;
    }
}
