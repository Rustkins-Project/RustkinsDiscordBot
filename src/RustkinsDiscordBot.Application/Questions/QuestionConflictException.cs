namespace RustkinsDiscordBot.Application.Questions;

public sealed class QuestionConflictException(string message) : Exception(message);
