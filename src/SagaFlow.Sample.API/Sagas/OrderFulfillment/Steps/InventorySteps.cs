using Microsoft.Extensions.Logging;
using SagaFlow.Core.Abstractions;

namespace SagaFlow.Sample.API.Sagas.OrderFulfillment.Steps;

public sealed class ReserveInventoryStep(
    ILogger<ReserveInventoryStep> logger) : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(
        OrderSagaData data, SagaStepContext context, CancellationToken ct)
    {
        logger.LogInformation("Reserving inventory for {ItemCount} items", data.Items.Count);

        await Task.Delay(150, ct);

        // Simulate out-of-stock scenario
        var outOfStock = data.Items.FirstOrDefault(i =>
            i.Sku.Equals("OUT-OF-STOCK", StringComparison.OrdinalIgnoreCase));

        if (outOfStock is not null)
        {
            return StepResult.Failure(
                $"SKU '{outOfStock.Sku}' is out of stock — cannot reserve {outOfStock.Quantity} units.",
                shouldRetry: false);
        }

        // Simulate intermittent failure (for retry testing)
        if (data.Items.Any(i => i.Sku == "FLAKY") && context.AttemptNumber == 1)
        {
            return StepResult.Failure("Inventory service temporarily unavailable.", shouldRetry: true);
        }

        data.ReservationId = $"RES-{Guid.NewGuid():N}"[..16];
        logger.LogInformation("Inventory reserved: {ReservationId}", data.ReservationId);

        return StepResult.Success(new Dictionary<string, object>
        {
            ["reservationId"] = data.ReservationId
        });
    }
}

public sealed class ReleaseInventoryStep(
    ILogger<ReleaseInventoryStep> logger) : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(
        OrderSagaData data, SagaStepContext context, CancellationToken ct)
    {
        logger.LogInformation("Releasing inventory reservation {ReservationId}", data.ReservationId);

        await Task.Delay(100, ct);

        logger.LogInformation("Inventory reservation {ReservationId} released", data.ReservationId);

        return StepResult.Success();
    }
}
