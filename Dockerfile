FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props NuGet.Config ./
COPY src/RustkinsDiscordBot.Domain/RustkinsDiscordBot.Domain.csproj src/RustkinsDiscordBot.Domain/
COPY src/RustkinsDiscordBot.Domain/packages.lock.json src/RustkinsDiscordBot.Domain/
COPY src/RustkinsDiscordBot.Application/RustkinsDiscordBot.Application.csproj src/RustkinsDiscordBot.Application/
COPY src/RustkinsDiscordBot.Application/packages.lock.json src/RustkinsDiscordBot.Application/
COPY src/RustkinsDiscordBot.Infrastructure/RustkinsDiscordBot.Infrastructure.csproj src/RustkinsDiscordBot.Infrastructure/
COPY src/RustkinsDiscordBot.Infrastructure/packages.lock.json src/RustkinsDiscordBot.Infrastructure/
COPY src/RustkinsDiscordBot.Api/RustkinsDiscordBot.Api.csproj src/RustkinsDiscordBot.Api/
COPY src/RustkinsDiscordBot.Api/packages.lock.json src/RustkinsDiscordBot.Api/
RUN dotnet restore src/RustkinsDiscordBot.Api/RustkinsDiscordBot.Api.csproj --configfile NuGet.Config --locked-mode
COPY src/ src/
RUN dotnet publish src/RustkinsDiscordBot.Api/RustkinsDiscordBot.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/* \
    && mkdir /data && chown app:app /data
WORKDIR /app
COPY --from=build /app/publish ./
USER app
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s CMD curl --fail --silent http://localhost:8080/health/ready > /dev/null || exit 1
ENTRYPOINT ["dotnet", "RustkinsDiscordBot.Api.dll"]
