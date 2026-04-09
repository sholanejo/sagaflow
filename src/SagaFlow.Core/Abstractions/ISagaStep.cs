using SagaFlow.Core.Builder;

namespace SagaFlow.Core.Abstractions;

/// <summary>
/// A single step in a saga. Implement this for both forward execution and compensation steps.
/// </summary>
public interface ISagaStep<TData> where TData : class
{
    Task<StepResult> ExecuteAsync(TData data, SagaStepContext context, CancellationToken ct = default);
}

/// <summary>
/// The result of a saga step execution.
/// </summary>
public sealed record StepResult
{
    public bool IsSuccess { get; init; }
    public string? Error { get; init; }
    public bool ShouldRetry { get; init; }
    public Dictionary<string, object> Metadata { get; init; } = [];

    public static StepResult Success(Dictionary<string, object>? metadata = null) =>
        new() { IsSuccess = true, Metadata = metadata ?? [] };

    public static StepResult Failure(string error, bool shouldRetry = false) =>
        new() { IsSuccess = false, Error = error, ShouldRetry = shouldRetry };
}

/// <summary>
/// Context passed to each step with saga-level information.
/// </summary>
public sealed record SagaStepContext
{
    public Guid SagaId { get; init; }
    public string SagaName { get; init; } = default!;
    public int StepIndex { get; init; }
    public string StepName { get; init; } = default!;
    public int AttemptNumber { get; init; }
    public string IdempotencyKey => $"{SagaId}:{StepName}:{AttemptNumber}";
}

/// <summary>
/// Starts and queries sagas.
/// </summary>
public interface ISagaOrchestrator
{
    Task<Guid> StartAsync<TSaga, TData>(TData data, CancellationToken ct = default)
        where TSaga : SagaDefinition<TData>
        where TData : class;

    Task<SagaInstanceInfo?> GetStatusAsync(Guid sagaId, CancellationToken ct = default);
}

/// <summary>
/// Saga status query result.
/// </summary>
public sealed record SagaInstanceInfo
{
    public Guid SagaId { get; init; }
    public string SagaName { get; init; } = default!;
    public string Status { get; init; } = default!;
    public string DataJson { get; init; } = default!;
    public DateTime StartedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public List<StepLog> Steps { get; init; } = [];
}

public sealed record StepLog
{
    public string StepName { get; init; } = default!;
    public string Type { get; init; } = default!; // "Execute" or "Compensate"
    public string Status { get; init; } = default!;
    public string? Error { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public int Attempt { get; init; }
}
