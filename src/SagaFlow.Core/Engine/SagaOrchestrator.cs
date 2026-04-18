using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SagaFlow.Core.Abstractions;
using SagaFlow.Core.Builder;
using SagaFlow.Core.Models;

namespace SagaFlow.Core.Engine;

/// <summary>
/// The core saga orchestrator. Executes saga steps in order,
/// persists state, and runs compensation on failure.
/// </summary>
public sealed class SagaOrchestrator : ISagaOrchestrator
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ISagaStore _store;
    private readonly ILogger<SagaOrchestrator> _logger;
    private readonly Dictionary<string, object> _sagaDefinitions = [];

    public SagaOrchestrator(
        IServiceProvider serviceProvider,
        ISagaStore store,
        ILogger<SagaOrchestrator> logger)
    {
        _serviceProvider = serviceProvider;
        _store = store;
        _logger = logger;
    }

    internal void RegisterSaga<TData>(SagaDefinition<TData> definition) where TData : class
    {
        _sagaDefinitions[definition.Name] = definition;
    }

    public async Task<Guid> StartAsync<TSaga, TData>(TData data, CancellationToken ct = default)
        where TSaga : SagaDefinition<TData>
        where TData : class
    {
        var definition = _serviceProvider.GetRequiredService<TSaga>();
        var dataJson = JsonSerializer.Serialize(data);
        var instance = SagaInstance.Create(definition.Name, dataJson);

        await _store.SaveAsync(instance, ct);

        _logger.LogInformation("Saga {SagaName} [{SagaId}] started with {StepCount} steps",
            definition.Name, instance.Id, definition.Steps.Count);

        // Execute the saga
        await ExecuteSagaAsync(instance, definition, data, ct);

        return instance.Id;
    }

    public async Task<SagaInstanceInfo?> GetStatusAsync(Guid sagaId, CancellationToken ct = default)
    {
        var instance = await _store.GetByIdAsync(sagaId, ct);
        if (instance is null) return null;

        return new SagaInstanceInfo
        {
            SagaId = instance.Id,
            SagaName = instance.SagaName,
            Status = instance.Status.ToString(),
            DataJson = instance.DataJson,
            StartedAt = instance.StartedAt,
            CompletedAt = instance.CompletedAt,
            Steps = instance.StepRecords.Select(r => new StepLog
            {
                StepName = r.StepName,
                Type = r.Type,
                Status = r.Status.ToString(),
                Error = r.Error,
                StartedAt = r.StartedAt,
                CompletedAt = r.CompletedAt,
                Attempt = r.Attempt
            }).ToList()
        };
    }

    private async Task ExecuteSagaAsync<TData>(
        SagaInstance instance,
        SagaDefinition<TData> definition,
        TData data,
        CancellationToken ct) where TData : class
    {
        var completedSteps = new List<SagaStepDefinition>();

        for (var i = 0; i < definition.Steps.Count; i++)
        {
            var stepDef = definition.Steps[i];
            instance.CurrentStepIndex = i;

            _logger.LogInformation("Saga [{SagaId}] executing step {StepIndex}: {StepName}",
                instance.Id, i, stepDef.StepName);

            var success = await ExecuteStepWithRetry(instance, stepDef, data, ct);

            if (success)
            {
                completedSteps.Add(stepDef);
                // Re-serialize data after each step (steps can mutate it)
                instance.DataJson = JsonSerializer.Serialize(data);
                await _store.UpdateAsync(instance, ct);
            }
            else
            {
                // Step failed after all retries — compensate
                _logger.LogWarning("Saga [{SagaId}] step {StepName} failed — starting compensation",
                    instance.Id, stepDef.StepName);

                instance.Status = SagaStatus.Compensating;
                await _store.UpdateAsync(instance, ct);

                await CompensateAsync(instance, completedSteps, data, ct);
                return;
            }
        }

        // All steps succeeded
        instance.Status = SagaStatus.Completed;
        instance.CompletedAt = DateTime.UtcNow;
        await _store.UpdateAsync(instance, ct);

        _logger.LogInformation("Saga [{SagaId}] completed successfully", instance.Id);
    }

    private async Task<bool> ExecuteStepWithRetry<TData>(
        SagaInstance instance,
        SagaStepDefinition stepDef,
        TData data,
        CancellationToken ct) where TData : class
    {
        var maxAttempts = stepDef.MaxRetries + 1;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var record = SagaStepRecord.ForExecution(instance.Id, stepDef.Index, stepDef.StepName, attempt);
            await _store.AddStepRecordAsync(record, ct);

            try
            {
                var step = (ISagaStep<TData>)_serviceProvider.GetRequiredService(stepDef.StepType);
                var context = new SagaStepContext
                {
                    SagaId = instance.Id,
                    SagaName = instance.SagaName,
                    StepIndex = stepDef.Index,
                    StepName = stepDef.StepName,
                    AttemptNumber = attempt
                };

                // Apply timeout if configured
                using var cts = stepDef.Timeout.HasValue
                    ? CancellationTokenSource.CreateLinkedTokenSource(ct)
                    : null;
                cts?.CancelAfter(stepDef.Timeout!.Value);
                var token = cts?.Token ?? ct;

                var result = await step.ExecuteAsync(data, context, token);

                if (result.IsSuccess)
                {
                    record.Status = StepStatus.Succeeded;
                    record.CompletedAt = DateTime.UtcNow;
                    await _store.UpdateStepRecordAsync(record, ct);

                    _logger.LogInformation("Saga [{SagaId}] step {StepName} succeeded (attempt {Attempt})",
                        instance.Id, stepDef.StepName, attempt);
                    return true;
                }

                record.Status = StepStatus.Failed;
                record.Error = result.Error;
                record.CompletedAt = DateTime.UtcNow;
                await _store.UpdateStepRecordAsync(record, ct);

                if (!result.ShouldRetry || attempt >= maxAttempts)
                {
                    instance.FailureReason = $"Step '{stepDef.StepName}' failed: {result.Error}";
                    return false;
                }

                // Exponential backoff before retry
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt));
                _logger.LogWarning("Saga [{SagaId}] step {StepName} failed (attempt {Attempt}) — retrying in {Delay}s",
                    instance.Id, stepDef.StepName, attempt, delay.TotalSeconds);
                await Task.Delay(delay, ct);
            }
            catch (Exception ex)
            {
                record.Status = StepStatus.Failed;
                record.Error = ex.Message;
                record.CompletedAt = DateTime.UtcNow;
                await _store.UpdateStepRecordAsync(record, ct);

                _logger.LogError(ex, "Saga [{SagaId}] step {StepName} threw exception on attempt {Attempt}",
                    instance.Id, stepDef.StepName, attempt);

                if (attempt >= maxAttempts)
                {
                    instance.FailureReason = $"Step '{stepDef.StepName}' threw: {ex.Message}";
                    return false;
                }

                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), ct);
            }
        }

        return false;
    }

    /// <summary>
    /// Compensate completed steps in reverse order.
    /// </summary>
    private async Task CompensateAsync<TData>(
        SagaInstance instance,
        List<SagaStepDefinition> completedSteps,
        TData data,
        CancellationToken ct) where TData : class
    {
        _logger.LogInformation("Saga [{SagaId}] compensating {Count} completed steps",
            instance.Id, completedSteps.Count);

        var compensationFailed = false;

        // Reverse order — last completed step compensates first
        for (var i = completedSteps.Count - 1; i >= 0; i--)
        {
            var stepDef = completedSteps[i];

            if (stepDef.CompensationType is null)
            {
                _logger.LogWarning("Saga [{SagaId}] step {StepName} has no compensation — skipping",
                    instance.Id, stepDef.StepName);
                continue;
            }

            var record = SagaStepRecord.ForCompensation(
                instance.Id, stepDef.Index, stepDef.CompensationName!);
            await _store.AddStepRecordAsync(record, ct);

            try
            {
                _logger.LogInformation("Saga [{SagaId}] compensating step {StepIndex}: {CompensationName}",
                    instance.Id, stepDef.Index, stepDef.CompensationName);

                var compensation = (ISagaStep<TData>)_serviceProvider.GetRequiredService(stepDef.CompensationType);
                var context = new SagaStepContext
                {
                    SagaId = instance.Id,
                    SagaName = instance.SagaName,
                    StepIndex = stepDef.Index,
                    StepName = stepDef.CompensationName!,
                    AttemptNumber = 1
                };

                var result = await compensation.ExecuteAsync(data, context, ct);

                record.Status = result.IsSuccess ? StepStatus.Compensated : StepStatus.CompensationFailed;
                record.Error = result.Error;
                record.CompletedAt = DateTime.UtcNow;
                await _store.UpdateStepRecordAsync(record, ct);

                if (!result.IsSuccess)
                {
                    _logger.LogError("Saga [{SagaId}] compensation {CompensationName} FAILED: {Error}",
                        instance.Id, stepDef.CompensationName, result.Error);
                    compensationFailed = true;
                }
            }
            catch (Exception ex)
            {
                record.Status = StepStatus.CompensationFailed;
                record.Error = ex.Message;
                record.CompletedAt = DateTime.UtcNow;
                await _store.UpdateStepRecordAsync(record, ct);

                _logger.LogError(ex, "Saga [{SagaId}] compensation {CompensationName} threw exception",
                    instance.Id, stepDef.CompensationName);
                compensationFailed = true;
            }
        }

        instance.Status = compensationFailed ? SagaStatus.Failed : SagaStatus.Compensated;
        instance.CompletedAt = DateTime.UtcNow;
        await _store.UpdateAsync(instance, ct);

        _logger.LogInformation("Saga [{SagaId}] compensation finished — status: {Status}",
            instance.Id, instance.Status);
    }
}
