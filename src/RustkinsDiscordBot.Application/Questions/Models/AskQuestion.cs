using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.Application.Questions.Models;

public sealed record AskQuestion(
    Guid IdempotencyKey,
    string Title,
    string Question,
    string Context,
    IReadOnlyList<QuestionReference> References
);
