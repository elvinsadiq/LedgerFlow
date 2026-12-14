using LedgerFlow.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace LedgerFlow.Api.Concurrency;

internal sealed class WriteConcurrencyGate(IOptions<PostgresOptions> options) : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(
        options.Value.MaxConcurrentWrites,
        options.Value.MaxConcurrentWrites);

    private readonly TimeSpan _acquireTimeout = TimeSpan.FromMilliseconds(options.Value.WriteAcquireTimeoutMs);

    public Task<bool> TryAcquireAsync(CancellationToken cancellationToken) =>
        _semaphore.WaitAsync(_acquireTimeout, cancellationToken);

    public void Release() => _semaphore.Release();

    public void Dispose() => _semaphore.Dispose();
}
