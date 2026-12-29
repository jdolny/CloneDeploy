using System.Security.Claims;
using CloneDeploy_Server.Backend.Auth;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.EntityFrameworkCore;

namespace CloneDeploy_Server.Backend.Data;

// Blazor circuits outlive the original HTTP request. Read the current principal on each operation.
public sealed class DeviceAccessSession(IHttpContextAccessor http)
{
    internal AuthenticationStateProvider? Circuit { get; set; }

    internal async Task<int?> ActorAsync()
    {
        var principal = Circuit == null ? http.HttpContext?.User : (await Circuit.GetAuthenticationStateAsync()).User;
        if (Circuit == null)
        {
            if (principal?.Identity?.IsAuthenticated != true) return null; // workers and unauthenticated requests
            // The agent handler uses a device GUID as NameIdentifier. Its certificate and
            // device are authorized by the agent endpoints, independently of user group rules.
            if (principal.Identity.AuthenticationType == AgentCertificateAuthentication.SchemeName &&
                !principal.Identities.Skip(1).Any()) return null;
        }
        return principal?.Identity?.IsAuthenticated == true &&
            int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    }
}

public sealed class DeviceAccessCircuit(DeviceAccessSession session, AuthenticationStateProvider authentication) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        session.Circuit = authentication;
        return Task.CompletedTask;
    }
}

public class CloneDeployDbFactory(IDbContextFactory<CloneDeployDbContext> factory, DeviceAccessSession? session = null) : ICloneDeployDbFactory
{
    public async Task<CloneDeployDbContext> CreateContextAsync()
    {
        DeviceScope? scope = null;
        if (session != null && await session.ActorAsync() is int actor)
        {
            await using var lookup = await factory.CreateDbContextAsync();
            scope = actor > 0 ? await DeviceScope.ResolveAsync(lookup, actor) : DeviceScope.Denied("Sign in required.");
        }
        var context = await factory.CreateDbContextAsync();
        context.Scope = scope;
        return context;
    }
}
