namespace RustkinsDiscordBot.Application.Activities.Models;

public sealed record ActivityDigestWorkItem(DateOnly ReportDate, ActivityDigestStage Stage);
