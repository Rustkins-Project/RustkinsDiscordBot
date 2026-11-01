FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY RustkinsDiscordBot.slnx ./
COPY src/RustkinsDiscordBot/RustkinsDiscordBot.csproj src/RustkinsDiscordBot/
RUN dotnet restore src/RustkinsDiscordBot/RustkinsDiscordBot.csproj
COPY src/RustkinsDiscordBot/ src/RustkinsDiscordBot/
RUN dotnet publish src/RustkinsDiscordBot/RustkinsDiscordBot.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/* \
    && mkdir /data && chown app:app /data
WORKDIR /app
COPY --from=build /app/publish ./
USER app
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s CMD curl --fail --silent http://localhost:8080/health/ready > /dev/null || exit 1
ENTRYPOINT ["dotnet", "RustkinsDiscordBot.dll"]
