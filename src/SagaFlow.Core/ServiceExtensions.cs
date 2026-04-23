using Microsoft.Extensions.DependencyInjection;
using SagaFlow.Core.Abstractions;
using SagaFlow.Core.Builder;
using SagaFlow.Core.Engine;

namespace SagaFlow.Core;

public sealed class SagaFlowBuilder
{
    public IServiceCollection Services { get; }

    internal SagaFlowBuilder(IServiceCollection services)
    {
        Services = services;
    }

    /// <summary>
    /// Register a saga definition and all its steps.
    /// </summary>
    public SagaFlowBuilder AddSaga<TSaga>() where TSaga : class
    {
        Services.AddTransient<TSaga>();

        // Resolve the saga to get step types, then register them
        // We use a factory pattern to defer registration
        Services.AddTransient<ISagaStepRegistration>(sp =>
            new SagaStepRegistration<TSaga>(typeof(TSaga)));

        return this;
    }
}

internal interface ISagaStepRegistration
{
    Type SagaType { get; }
}

internal sealed class SagaStepRegistration<TSaga>(Type sagaType) : ISagaStepRegistration
{
    public Type SagaType => sagaType;
}

public static class SagaFlowServiceExtensions
{
    /// <summary>
    /// Add SagaFlow to the service collection.
    /// </summary>
    public static IServiceCollection AddSagaFlow(
        this IServiceCollection services,
        Action<SagaFlowBuilder> configure)
    {
        services.AddSingleton<SagaOrchestrator>();
        services.AddSingleton<ISagaOrchestrator>(sp => sp.GetRequiredService<SagaOrchestrator>());

        var builder = new SagaFlowBuilder(services);
        configure(builder);

        return services;
    }
}
