namespace RustkinsDiscordBot.Application.Questions;

public sealed record QuestionMessageLocation(
    ulong GuildId,
    ulong ChannelId,
    ulong MessageId,
    ulong ThreadId
);
