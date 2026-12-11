namespace Sirh.BuildingBlocks.Application.Abstractions;

public interface IDistributedJobLock
{
    Task<IAsyncDisposable?> TryAcquireAsync(
        string resourceName,
        CancellationToken cancellationToken = default);
}
