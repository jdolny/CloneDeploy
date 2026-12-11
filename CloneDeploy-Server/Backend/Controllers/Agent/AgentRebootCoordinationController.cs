using System.Security.Claims;
using CloneDeploy_Agent.Contracts;
using CloneDeploy_Server.Backend.Auth;
using CloneDeploy_Server.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloneDeploy_Server.Backend.Controllers.Agent;

[ApiController]
[Route("api/agent/v1/reboot-coordination")]
[Authorize(Policy = AgentCertificateAuthentication.PolicyName)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AgentRebootCoordinationController(RebootCoordinationRuntime runtime) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(2048)]
    public async Task<IActionResult> Post(AgentRebootRequest request, CancellationToken ct)
    {
        if (!Request.IsHttps) return BadRequest();
        var id = int.Parse(User.FindFirstValue(AgentCertificateAuthentication.DeviceIdClaim)!);
        return Ok(await runtime.ProcessAsync(id, request, ct));
    }
}
