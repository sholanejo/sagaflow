using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SagaFlow.Core.Abstractions;
using SagaFlow.Core.Builder;
using SagaFlow.Core.Engine;
using SagaFlow.Core.Models;
using Xunit;

namespace SagaFlow.Core.Tests;

// ── Test saga data ──────────────────────────────────────────
public class TestSagaData
{
    public string OrderId { get; set; } = "ORD-1";
    public List<string> ExecutionLog { get; set; } = [];
    public bool ShouldFailAtStep2 { get; set; }
    public bool ShouldRetryAtStep1 { get; set; }
}

// ── Test steps ──────────────────────────────────────────────
public class Step1Execute : ISagaStep<TestSagaData>
{
    public Task<StepResult> ExecuteAsync(TestSagaData data, SagaStepContext ctx, CancellationToken ct)
    {
        if (data.ShouldRetryAtStep1 && ctx.AttemptNumber == 1)
        {
            data.ExecutionLog.Add("Step1:Failed:Attempt1");
            return Task.FromResult(StepResult.Failure("Transient error", shouldRetry: true));
        }
        data.ExecutionLog.Add($"Step1:Execute:Attempt{ctx.AttemptNumber}");
        return Task.FromResult(StepResult.Success());
    }
}

public class Step1Compensate : ISagaStep<TestSagaData>
{
    public Task<StepResult> ExecuteAsync(TestSagaData data, SagaStepContext ctx, CancellationToken ct)
    {
        data.ExecutionLog.Add("Step1:Compensate");
        return Task.FromResult(StepResult.Success());
    }
}

public class Step2Execute : ISagaStep<TestSagaData>
{
    public Task<StepResult> ExecuteAsync(TestSagaData data, SagaStepContext ctx, CancellationToken ct)
    {
        if (data.ShouldFailAtStep2)
        {
            data.ExecutionLog.Add("Step2:Failed");
            return Task.FromResult(StepResult.Failure("Inventory unavailable"));
        }
        data.ExecutionLog.Add("Step2:Execute");
        return Task.FromResult(StepResult.Success());
    }
}

public class Step2Compensate : ISagaStep<TestSagaData>
{
    public Task<StepResult> ExecuteAsync(TestSagaData data, SagaStepContext ctx, CancellationToken ct)
    {
        data.ExecutionLog.Add("Step2:Compensate");
        return Task.FromResult(StepResult.Success());
    }
}

public class Step3Execute : ISagaStep<TestSagaData>
{
    public Task<StepResult> ExecuteAsync(TestSagaData data, SagaStepContext ctx, CancellationToken ct)
    {
        data.ExecutionLog.Add("Step3:Execute");
        return Task.FromResult(StepResult.Success());
    }
}

public class Step3Compensate : ISagaStep<TestSagaData>
{
    public Task<StepResult> ExecuteAsync(TestSagaData data, SagaStepContext ctx, CancellationToken ct)
    {
        data.ExecutionLog.Add("Step3:Compensate");
        return Task.FromResult(StepResult.Success());
    }
}

// ── Test saga definition ────────────────────────────────────
public class TestSaga : SagaDefinition<TestSagaData>
{
    public TestSaga()
    {
        Name = "TestSaga";

        Step<Step1Execute>()
            .WithCompensation<Step1Compensate>()
            .WithRetries(2);

        Step<Step2Execute>()
            .WithCompensation<Step2Compensate>();

        Step<Step3Execute>()
            .WithCompensation<Step3Compensate>();
    }
}

// ── In-memory saga store ────────────────────────────────────
public class InMemorySagaStore : ISagaStore
{
    public readonly Dictionary<Guid, SagaInstance> Instances = [];
    public readonly List<SagaStepRecord> Records = [];

    public Task SaveAsync(SagaInstance instance, CancellationToken ct)
    {
        Instances[instance.Id] = instance;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(SagaInstance instance, CancellationToken ct)
    {
        Instances[instance.Id] = instance;
        return Task.CompletedTask;
    }

    public Task<SagaInstance?> GetByIdAsync(Guid sagaId, CancellationToken ct)
    {
        Instances.TryGetValue(sagaId, out var instance);
        if (instance is not null) instance.StepRecords = Records.Where(r => r.SagaInstanceId == sagaId).ToList();
        return Task.FromResult(instance);
    }

    public Task AddStepRecordAsync(SagaStepRecord record, CancellationToken ct)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }

    public Task UpdateStepRecordAsync(SagaStepRecord record, CancellationToken ct)
    {
        return Task.CompletedTask;
    }
}

// ── Tests ───────────────────────────────────────────────────
public class SagaOrchestratorTests
{
    private (SagaOrchestrator Orchestrator, InMemorySagaStore Store) CreateOrchestrator()
    {
        var services = new ServiceCollection();
        //services.AddLogging(b => b.AddConsole());
        services.AddTransient<TestSaga>();
        services.AddTransient<Step1Execute>();
        services.AddTransient<Step1Compensate>();
        services.AddTransient<Step2Execute>();
        services.AddTransient<Step2Compensate>();
        services.AddTransient<Step3Execute>();
        services.AddTransient<Step3Compensate>();

        var store = new InMemorySagaStore();
        services.AddSingleton<ISagaStore>(store);

        var sp = services.BuildServiceProvider();
        var orchestrator = new SagaOrchestrator(
            sp, store, sp.GetRequiredService<ILogger<SagaOrchestrator>>());

        return (orchestrator, store);
    }

    [Fact]
    public async Task AllStepsSucceed_SagaCompletes()
    {
        var (orchestrator, store) = CreateOrchestrator();
        var data = new TestSagaData();

        var sagaId = await orchestrator.StartAsync<TestSaga, TestSagaData>(data);

        var instance = await store.GetByIdAsync(sagaId, default);
        Assert.Equal(SagaStatus.Completed, instance!.Status);
        Assert.Equal(["Step1:Execute:Attempt1", "Step2:Execute", "Step3:Execute"], data.ExecutionLog);
    }

    [Fact]
    public async Task Step2Fails_CompensatesStep1InReverse()
    {
        var (orchestrator, store) = CreateOrchestrator();
        var data = new TestSagaData { ShouldFailAtStep2 = true };

        var sagaId = await orchestrator.StartAsync<TestSaga, TestSagaData>(data);

        var instance = await store.GetByIdAsync(sagaId, default);
        Assert.Equal(SagaStatus.Compensated, instance!.Status);

        // Step1 executed, Step2 failed, then Step1 was compensated
        Assert.Equal(["Step1:Execute:Attempt1", "Step2:Failed", "Step1:Compensate"], data.ExecutionLog);
    }

    [Fact]
    public async Task Step1Retries_ThenSucceeds()
    {
        var (orchestrator, store) = CreateOrchestrator();
        var data = new TestSagaData { ShouldRetryAtStep1 = true };

        var sagaId = await orchestrator.StartAsync<TestSaga, TestSagaData>(data);

        var instance = await store.GetByIdAsync(sagaId, default);
        Assert.Equal(SagaStatus.Completed, instance!.Status);

        // First attempt failed, second succeeded, then steps 2 and 3 ran
        Assert.Equal(
            ["Step1:Failed:Attempt1", "Step1:Execute:Attempt2", "Step2:Execute", "Step3:Execute"],
            data.ExecutionLog);
    }

    [Fact]
    public async Task SagaStatus_IncludesStepTimeline()
    {
        var (orchestrator, store) = CreateOrchestrator();
        var data = new TestSagaData();

        var sagaId = await orchestrator.StartAsync<TestSaga, TestSagaData>(data);

        var status = await orchestrator.GetStatusAsync(sagaId);
        Assert.NotNull(status);
        Assert.Equal("Completed", status!.Status);
        Assert.Equal(3, status.Steps.Count);
        Assert.All(status.Steps, s => Assert.Equal("Succeeded", s.Status));
    }

    [Fact]
    public async Task CompensatedSaga_IncludesCompensationInTimeline()
    {
        var (orchestrator, store) = CreateOrchestrator();
        var data = new TestSagaData { ShouldFailAtStep2 = true };

        var sagaId = await orchestrator.StartAsync<TestSaga, TestSagaData>(data);

        var status = await orchestrator.GetStatusAsync(sagaId);
        Assert.NotNull(status);
        Assert.Equal("Compensated", status!.Status);

        // Should have: Step1 Execute (succeeded), Step2 Execute (failed), Step1 Compensate (compensated)
        var compensations = status.Steps.Where(s => s.Type == "Compensate").ToList();
        Assert.Single(compensations);
        Assert.Equal("Step1Compensate", compensations[0].StepName);
    }
}
