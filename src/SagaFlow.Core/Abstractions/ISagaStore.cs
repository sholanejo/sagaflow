using SagaFlow.Core.Models;

namespace SagaFlow.Core.Abstractions;

/// <summary>
/// Persists saga state and step history.
/// </summary>
public interface ISagaStore
{
    Task SaveAsync(SagaInstance instance, CancellationToken ct = default);
    Task UpdateAsync(SagaInstance instance, CancellationToken ct = default);
    Task<SagaInstance?> GetByIdAsync(Guid sagaId, CancellationToken ct = default);
    Task AddStepRecordAsync(SagaStepRecord record, CancellationToken ct = default);
    Task UpdateStepRecordAsync(SagaStepRecord record, CancellationToken ct = default);
}

/// <summary>
/// Transport for cross-service saga communication (optional — for distributed sagas).
/// </summary>
public interface ISagaTransport
{
    Task PublishAsync(string exchange, string routingKey, object message, CancellationToken ct = default);
    Task SubscribeAsync(string queue, string exchange, string routingKey,
        Func<string, CancellationToken, Task> handler, CancellationToken ct = default);
}
