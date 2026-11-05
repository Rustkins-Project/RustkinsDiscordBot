using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Http;
using RustkinsDiscordBot.Application.Team;

namespace RustkinsDiscordBot.Api.Security;

public sealed class ServiceTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemes,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<InternalApiOptions> internalApi,
    IProblemDetailsService problemDetailsService,
    TeamDirectory team
) : AuthenticationHandler<AuthenticationSchemeOptions>(schemes, logger, encoder)
{
    public const string SchemeName = "InternalBearer";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var values))
            return Task.FromResult(AuthenticateResult.NoResult());

        if (
            !AuthenticationHeaderValue.TryParse(values.ToString(), out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(header.Parameter)
        )
            return Task.FromResult(AuthenticateResult.Fail("Invalid service credentials."));

        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(header.Parameter));
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(internalApi.Value.ServiceToken));
        var claims = new List<Claim>();
        if (CryptographicOperations.FixedTimeEquals(supplied, expected))
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, "internal-service"));
            claims.Add(new Claim(SecurityClaims.CredentialKind, SecurityClaims.ServiceCredential));
        }
        else
        {
            foreach (var client in internalApi.Value.Clients)
            {
                expected = SHA256.HashData(Encoding.UTF8.GetBytes(client.Token));
                if (!CryptographicOperations.FixedTimeEquals(supplied, expected))
                    continue;
                if (team.FindDiscordId(client.GitHubLogin) is null)
                    break;
                claims.Add(new Claim(ClaimTypes.NameIdentifier, client.GitHubLogin));
                claims.Add(
                    new Claim(SecurityClaims.CredentialKind, SecurityClaims.AiClientCredential)
                );
                break;
            }
        }
        if (claims.Count == 0)
            return Task.FromResult(AuthenticateResult.Fail("Invalid service credentials."));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(
            AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName))
        );
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        await WriteProblemAsync(
            StatusCodes.Status401Unauthorized,
            "Authentication required",
            "unauthenticated"
        );
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status403Forbidden, "Access forbidden", "forbidden");

    private async Task WriteProblemAsync(int status, string title, string errorCode)
    {
        Response.StatusCode = status;
        await problemDetailsService.WriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = Context,
                ProblemDetails = ApiProblem.Create(Context, status, title, errorCode),
            }
        );
    }
}
