namespace RustkinsDiscordBot.Domain.Questions;

public enum QuestionStatus
{
    Pending,
    Answered,
}

public static class QuestionStatusValues
{
    public static string ToValue(this QuestionStatus status) =>
        status switch
        {
            QuestionStatus.Pending => "pending",
            QuestionStatus.Answered => "answered",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static QuestionStatus Parse(string value) =>
        value switch
        {
            "pending" => QuestionStatus.Pending,
            "answered" => QuestionStatus.Answered,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown question status."
            ),
        };
}
