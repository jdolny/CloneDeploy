using System.Security.Claims;
using CloneDeploy_Server.Backend.Auth;
using CloneDeploy_Server.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloneDeploy_Server.Backend.Controllers.Agent;

[ApiController]
[Route("api/agent/v1/monitoring")]
[Authorize(Policy = AgentCertificateAuthentication.PolicyName)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AgentMonitoringController(MonitoringConfigurationService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (!Request.IsHttps) return BadRequest();
        var id = int.Parse(User.FindFirstValue(AgentCertificateAuthentication.DeviceIdClaim)!);
        return Ok(await service.ForDeviceAsync(id, ct));
    }
}
