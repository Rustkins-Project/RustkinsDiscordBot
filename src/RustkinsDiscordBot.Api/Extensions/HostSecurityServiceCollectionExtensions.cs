using RustkinsDiscordBot.Api.Configuration;
using RustkinsDiscordBot.Api.Security;

namespace RustkinsDiscordBot.Api.Extensions;

public static class HostSecurityServiceCollectionExtensions
{
    public static IServiceCollection AddRustkinsBotSecurity(this IServiceCollection services)
    {
        services
            .AddOptions<InternalApiOptions>()
            .BindConfiguration(InternalApiOptions.SectionName)
            .Validate(
                options =>
                    options.ServiceToken.Length >= 32
                    && options.Clients.Count > 0
                    && options.Clients.All(client =>
                        client.Token.Length >= 32 && !string.IsNullOrWhiteSpace(client.GitHubLogin)
                    )
                    && options
                        .Clients.Select(client => client.Token)
                        .Distinct(StringComparer.Ordinal)
                        .Count() == options.Clients.Count
                    && options.Clients.All(client => client.Token != options.ServiceToken)
                    && options.MaxQuestionsPerHour > 0,
                "InternalApi service token and at least one unique AI client credential are required."
            )
            .ValidateOnStart();

        services
            .AddAuthentication(ServiceTokenAuthenticationHandler.SchemeName)
            .AddScheme<
                Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions,
                ServiceTokenAuthenticationHandler
            >(ServiceTokenAuthenticationHandler.SchemeName, _ => { });
        services
            .AddAuthorizationBuilder()
            .AddPolicy(
                SecurityPolicies.InternalApi,
                policy =>
                    policy.RequireClaim(
                        SecurityClaims.CredentialKind,
                        SecurityClaims.ServiceCredential
                    )
            )
            .AddPolicy(
                SecurityPolicies.AiClient,
                policy =>
                    policy.RequireClaim(
                        SecurityClaims.CredentialKind,
                        SecurityClaims.AiClientCredential
                    )
            );

        return services;
    }
}
