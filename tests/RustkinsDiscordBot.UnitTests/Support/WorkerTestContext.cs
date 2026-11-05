using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace RustkinsDiscordBot.UnitTests;

internal sealed class WorkerTestContext : IDisposable
{
    private readonly ServiceProvider _provider;

    public WorkerTestContext(params object[] services)
    {
        var registrations = new ServiceCollection();
        foreach (var service in services)
        foreach (var contract in service.GetType().GetInterfaces())
            registrations.AddSingleton(contract, service);
        foreach (var service in services)
            registrations.AddSingleton(service.GetType(), service);
        _provider = registrations.BuildServiceProvider();
    }

    public IServiceScopeFactory Scopes => _provider.GetRequiredService<IServiceScopeFactory>();

    public void Dispose() => _provider.Dispose();
}

internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}

internal static class TestLogger<T>
{
    public static NullLogger<T> Instance => NullLogger<T>.Instance;
}
