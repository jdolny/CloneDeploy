using System.Security.Claims;
using CloneDeploy_Server.Backend.Services;
using Microsoft.AspNetCore.Authorization;

namespace CloneDeploy_Server.Backend.Auth;

// Create one evaluation per operation. Only the inputs to the handlers are reused,
// never a policy decision from another request or Blazor event.
internal sealed class PermissionEvaluation(ClaimsPrincipal user, IAuthorizationService authorization)
{
    internal ClaimsPrincipal User => user;
    internal bool EnrollmentVerified { get; set; }
    internal DirectoryApplicationAccessResult? Access { get; set; }
    internal IReadOnlySet<string>? Grants { get; set; }

    public async Task<bool> AllowsAsync(string policy) =>
        (await authorization.AuthorizeAsync(user, this, policy)).Succeeded;

    public async Task<bool> AllowsAsync(AuthorizationPolicy policy) =>
        (await authorization.AuthorizeAsync(user, this, policy)).Succeeded;

    internal static PermissionEvaluation? From(AuthorizationHandlerContext context) =>
        context.Resource is PermissionEvaluation evaluation && ReferenceEquals(evaluation.User, context.User)
            ? evaluation : null;
}
