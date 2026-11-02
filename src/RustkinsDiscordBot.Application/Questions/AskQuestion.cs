using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Application.Questions;

public sealed record AskQuestion(
    Guid IdempotencyKey,
    string Title,
    string Question,
    string Context,
    IReadOnlyList<QuestionReference> References
);
