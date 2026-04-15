namespace SagaFlow.Core.Models;

public enum SagaStatus
{
    Running,
    Completed,
    Compensating,
    Compensated,
    Failed
}

public enum StepStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
    Compensating,
    Compensated,
    CompensationFailed
}

/// <summary>
/// Represents a single instance of a running or completed saga.
/// </summary>
public sealed class SagaInstance
{
    public Guid Id { get; set; }
    public string SagaName { get; set; } = default!;
    public SagaStatus Status { get; set; }
    public string DataJson { get; set; } = default!;
    public int CurrentStepIndex { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? FailureReason { get; set; }

    public List<SagaStepRecord> StepRecords { get; set; } = [];

    public static SagaInstance Create(string sagaName, string dataJson) => new()
    {
        Id = Guid.NewGuid(),
        SagaName = sagaName,
        Status = SagaStatus.Running,
        DataJson = dataJson,
        CurrentStepIndex = 0,
        StartedAt = DateTime.UtcNow
    };
}

/// <summary>
/// An audit record for a single step execution or compensation.
/// </summary>
public sealed class SagaStepRecord
{
    public Guid Id { get; set; }
    public Guid SagaInstanceId { get; set; }
    public int StepIndex { get; set; }
    public string StepName { get; set; } = default!;
    public string Type { get; set; } = default!; // "Execute" or "Compensate"
    public StepStatus Status { get; set; }
    public string? Error { get; set; }
    public int Attempt { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public static SagaStepRecord ForExecution(Guid sagaId, int index, string stepName, int attempt) => new()
    {
        Id = Guid.NewGuid(),
        SagaInstanceId = sagaId,
        StepIndex = index,
        StepName = stepName,
        Type = "Execute",
        Status = StepStatus.Running,
        Attempt = attempt,
        StartedAt = DateTime.UtcNow
    };

    public static SagaStepRecord ForCompensation(Guid sagaId, int index, string stepName) => new()
    {
        Id = Guid.NewGuid(),
        SagaInstanceId = sagaId,
        StepIndex = index,
        StepName = stepName,
        Type = "Compensate",
        Status = StepStatus.Compensating,
        Attempt = 1,
        StartedAt = DateTime.UtcNow
    };
}
