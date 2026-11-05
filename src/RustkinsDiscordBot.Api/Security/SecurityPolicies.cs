namespace RustkinsDiscordBot.Api.Security;

public static class SecurityPolicies
{
    public const string InternalApi = "InternalApi";
    public const string AiClient = "AiClient";
}

public static class SecurityClaims
{
    public const string CredentialKind = "credential_kind";
    public const string ServiceCredential = "service";
    public const string AiClientCredential = "ai-client";
}
