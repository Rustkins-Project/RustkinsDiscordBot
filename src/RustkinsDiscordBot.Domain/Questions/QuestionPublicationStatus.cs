namespace RustkinsDiscordBot.Domain.Questions;

public enum QuestionPublicationStatus
{
    Pending,
    Published,
    Failed,
}

public static class QuestionPublicationStatusValues
{
    public static string ToValue(this QuestionPublicationStatus status) =>
        status switch
        {
            QuestionPublicationStatus.Pending => "pending",
            QuestionPublicationStatus.Published => "published",
            QuestionPublicationStatus.Failed => "failed",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static QuestionPublicationStatus Parse(string value) =>
        value switch
        {
            "pending" => QuestionPublicationStatus.Pending,
            "published" => QuestionPublicationStatus.Published,
            "failed" => QuestionPublicationStatus.Failed,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Unknown question publication status."
            ),
        };
}
