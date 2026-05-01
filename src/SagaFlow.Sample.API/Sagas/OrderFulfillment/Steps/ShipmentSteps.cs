using Microsoft.Extensions.Logging;
using SagaFlow.Core.Abstractions;

namespace SagaFlow.Sample.API.Sagas.OrderFulfillment.Steps;

public sealed class CreateShipmentStep(
    ILogger<CreateShipmentStep> logger) : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(
        OrderSagaData data, SagaStepContext context, CancellationToken ct)
    {
        logger.LogInformation("Creating shipment for order {OrderId}", data.OrderId);

        await Task.Delay(300, ct);

        // Simulate shipment creation failure
        if (data.Items.Any(i => i.Sku == "NO-SHIP"))
        {
            return StepResult.Failure("Shipping unavailable for this destination.", shouldRetry: false);
        }

        data.ShipmentId = $"SHIP-{Guid.NewGuid():N}"[..18];
        logger.LogInformation("Shipment {ShipmentId} created for order {OrderId}",
            data.ShipmentId, data.OrderId);

        return StepResult.Success(new Dictionary<string, object>
        {
            ["shipmentId"] = data.ShipmentId
        });
    }
}

public sealed class CancelShipmentStep(
    ILogger<CancelShipmentStep> logger) : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(
        OrderSagaData data, SagaStepContext context, CancellationToken ct)
    {
        logger.LogInformation("Cancelling shipment {ShipmentId}", data.ShipmentId);

        await Task.Delay(100, ct);

        logger.LogInformation("Shipment {ShipmentId} cancelled", data.ShipmentId);

        return StepResult.Success();
    }
}
