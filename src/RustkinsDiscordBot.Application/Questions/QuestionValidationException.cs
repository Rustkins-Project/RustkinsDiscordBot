namespace RustkinsDiscordBot.Application.Questions;

public sealed class QuestionValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("Question validation failed.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
