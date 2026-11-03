using RustkinsDiscordBot.Api.Reliability;
using RustkinsDiscordBot.Application.Questions;
using RustkinsDiscordBot.Application.Questions.Contracts;

namespace RustkinsDiscordBot.Api.Questions;

public sealed class QuestionWorker(
    IServiceScopeFactory scopes,
    ILogger<QuestionWorker> logger,
    TimeProvider timeProvider
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), timeProvider);
        do
        {
            try
            {
                await ProcessAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Question worker cycle failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IQuestionStore>();
        var workflow = scope.ServiceProvider.GetRequiredService<QuestionWorkflow>();
        var now = timeProvider.GetUtcNow();
        foreach (var question in await store.GetDuePublicationsAsync(now, cancellationToken))
        {
            try
            {
                await workflow.PublishAsync(question, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                logger.LogWarning(
                    exception,
                    "Question publication failed for {QuestionId}",
                    question.Id
                );
                if (
                    await store.FailPublicationAsync(
                        question.Id,
                        now,
                        failure.ErrorCode,
                        cancellationToken,
                        failure.Retryable,
                        failure.RetryNotBefore
                    )
                )
                    logger.LogError(
                        "Question publication {QuestionId} moved to the dead-letter queue",
                        question.Id
                    );
            }
        }
        foreach (var question in await store.GetDueAnswerNoticesAsync(now, cancellationToken))
        {
            try
            {
                await workflow.NotifyAnsweredAsync(question, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failure = ProviderFailureClassifier.Classify(exception);
                logger.LogWarning(
                    exception,
                    "Question answer notice failed for {QuestionId}",
                    question.Id
                );
                if (
                    await store.FailAnswerNoticeAsync(
                        question.Id,
                        now,
                        failure.ErrorCode,
                        cancellationToken,
                        failure.Retryable,
                        failure.RetryNotBefore
                    )
                )
                    logger.LogError(
                        "Question answer notice {QuestionId} moved to the dead-letter queue",
                        question.Id
                    );
            }
        }
    }
}
