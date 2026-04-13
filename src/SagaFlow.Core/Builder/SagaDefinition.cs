using SagaFlow.Core.Abstractions;

namespace SagaFlow.Core.Builder;

/// <summary>
/// Base class for defining a saga. Override the constructor to add steps.
/// </summary>
public abstract class SagaDefinition<TData> where TData : class
{
    public string Name { get; protected set; } = default!;
    internal List<SagaStepDefinition> Steps { get; } = [];

    /// <summary>
    /// Add a forward step to the saga.
    /// </summary>
    protected StepBuilder<TData> Step<TStep>() where TStep : ISagaStep<TData>
    {
        var definition = new SagaStepDefinition
        {
            StepName = typeof(TStep).Name,
            StepType = typeof(TStep),
            Index = Steps.Count
        };

        Steps.Add(definition);
        return new StepBuilder<TData>(definition);
    }
}

/// <summary>
/// Fluent builder for configuring individual saga steps.
/// </summary>
public sealed class StepBuilder<TData> where TData : class
{
    private readonly SagaStepDefinition _definition;

    internal StepBuilder(SagaStepDefinition definition)
    {
        _definition = definition;
    }

    /// <summary>
    /// Define the compensation (rollback) step for this forward step.
    /// </summary>
    public StepBuilder<TData> WithCompensation<TCompensation>() where TCompensation : ISagaStep<TData>
    {
        _definition.CompensationType = typeof(TCompensation);
        _definition.CompensationName = typeof(TCompensation).Name;
        return this;
    }

    /// <summary>
    /// Set the maximum retry count before triggering compensation.
    /// </summary>
    public StepBuilder<TData> WithRetries(int maxRetries)
    {
        _definition.MaxRetries = maxRetries;
        return this;
    }

    /// <summary>
    /// Set a timeout for this step.
    /// </summary>
    public StepBuilder<TData> WithTimeout(TimeSpan timeout)
    {
        _definition.Timeout = timeout;
        return this;
    }
}

/// <summary>
/// Internal model for a registered step.
/// </summary>
public sealed class SagaStepDefinition
{
    public int Index { get; set; }
    public string StepName { get; set; } = default!;
    public Type StepType { get; set; } = default!;
    public Type? CompensationType { get; set; }
    public string? CompensationName { get; set; }
    public int MaxRetries { get; set; } = 0;
    public TimeSpan? Timeout { get; set; }
}
