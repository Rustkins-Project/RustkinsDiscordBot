using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RustkinsDiscordBot.Api.Http.Responses;
using RustkinsDiscordBot.Api.Security;
using RustkinsDiscordBot.Application.Team;

namespace RustkinsDiscordBot.Api.Http;

[ApiController]
[Route("internal/status")]
[Authorize(Policy = SecurityPolicies.InternalApi)]
public sealed class InternalStatusController(TeamDirectory teamDirectory) : ControllerBase
{
    [HttpGet]
    public ActionResult<InternalStatusResponse> Get() =>
        Ok(new InternalStatusResponse("available", teamDirectory.Count));
}
