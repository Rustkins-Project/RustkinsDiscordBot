namespace RustkinsDiscordBot.Infrastructure.Persistence;

internal enum DurableQueueState
{
    Pending,
    Completed,
    Failed,
    Cancelled,
}

internal static class DurableQueueStateValues
{
    public static string ToValue(this DurableQueueState state) =>
        state switch
        {
            DurableQueueState.Pending => "pending",
            DurableQueueState.Completed => "completed",
            DurableQueueState.Failed => "failed",
            DurableQueueState.Cancelled => "cancelled",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };
}

internal enum QuestionAnswerNoticeState
{
    None,
    Pending,
    Completed,
    Failed,
}

internal static class QuestionAnswerNoticeStateValues
{
    public static string ToValue(this QuestionAnswerNoticeState state) =>
        state switch
        {
            QuestionAnswerNoticeState.None => "none",
            QuestionAnswerNoticeState.Pending => "pending",
            QuestionAnswerNoticeState.Completed => "completed",
            QuestionAnswerNoticeState.Failed => "failed",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };
}
