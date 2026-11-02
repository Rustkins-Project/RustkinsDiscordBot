namespace RustkinsDiscordBot.Application.Questions.Models;

public sealed record QuestionMessageLocation(
    ulong GuildId,
    ulong ChannelId,
    ulong MessageId,
    ulong ThreadId
);
