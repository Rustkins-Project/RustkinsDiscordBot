using System.Runtime.CompilerServices;
using RustkinsDiscordBot.Api.Discord;

namespace RustkinsDiscordBot.UnitTests;

internal sealed class FakeDiscordRestClient : IDiscordRestClient
{
    public ulong CurrentUserId { get; set; } = 42;
    public int CurrentUserCalls { get; private set; }
    public int RequestedBatchSize { get; private set; }
    public List<DiscordRestMessage> Messages { get; } = [];
    public List<DiscordSendCall> Sends { get; } = [];
    public List<DiscordModifyCall> Modifications { get; } = [];
    public List<DiscordThreadCall> ThreadCreations { get; } = [];
    public Queue<ulong> SentMessageIds { get; } = [];
    public Queue<Exception> SendFailures { get; } = [];
    public Queue<Exception> ModifyFailures { get; } = [];
    public Exception? CurrentUserFailure { get; set; }
    public Exception? MessageEnumerationFailure { get; set; }
    public Exception? ThreadCreationFailure { get; set; }
    public DiscordGuildThread CreatedThread { get; set; } = new(300, 20);
    public DiscordGuildThread? RecoveredThread { get; set; }

    public async IAsyncEnumerable<DiscordRestMessage> GetMessagesAsync(
        ulong channelId,
        int batchSize,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        RequestedBatchSize = batchSize;
        if (MessageEnumerationFailure is not null)
            throw MessageEnumerationFailure;
        foreach (var message in Messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return message;
            await Task.Yield();
        }
    }

    public Task<ulong> GetCurrentUserIdAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CurrentUserCalls++;
        return CurrentUserFailure is null
            ? Task.FromResult(CurrentUserId)
            : Task.FromException<ulong>(CurrentUserFailure);
    }

    public Task<ulong> SendMessageAsync(
        ulong channelId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        Sends.Add(new DiscordSendCall(channelId, content, [.. allowedUserIds]));
        if (SendFailures.TryDequeue(out var failure))
            return Task.FromException<ulong>(failure);
        return Task.FromResult(SentMessageIds.TryDequeue(out var id) ? id : 100UL);
    }

    public Task ModifyMessageAsync(
        ulong channelId,
        ulong messageId,
        string content,
        IReadOnlyList<ulong> allowedUserIds,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        Modifications.Add(
            new DiscordModifyCall(channelId, messageId, content, [.. allowedUserIds])
        );
        return ModifyFailures.TryDequeue(out var failure)
            ? Task.FromException(failure)
            : Task.CompletedTask;
    }

    public Task<DiscordGuildThread> CreateGuildThreadAsync(
        ulong channelId,
        ulong messageId,
        string name,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThreadCreations.Add(new DiscordThreadCall(channelId, messageId, name));
        return ThreadCreationFailure is null
            ? Task.FromResult(CreatedThread)
            : Task.FromException<DiscordGuildThread>(ThreadCreationFailure);
    }

    public Task<DiscordGuildThread?> GetGuildThreadAsync(
        ulong channelId,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(RecoveredThread);
    }
}

internal sealed record DiscordSendCall(
    ulong ChannelId,
    string Content,
    IReadOnlyList<ulong> AllowedUserIds
);

internal sealed record DiscordModifyCall(
    ulong ChannelId,
    ulong MessageId,
    string Content,
    IReadOnlyList<ulong> AllowedUserIds
);

internal sealed record DiscordThreadCall(ulong ChannelId, ulong MessageId, string Name);
