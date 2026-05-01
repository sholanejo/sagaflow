using SagaFlow.Core.Builder;
using SagaFlow.Sample.API.Sagas.OrderFulfillment.Steps;

namespace SagaFlow.Sample.API.Sagas.OrderFulfillment;

/// <summary>
/// The saga data — shared state that each step can read and mutate.
/// </summary>
public sealed class OrderSagaData
{
    public Guid OrderId { get; set; }
    public string CustomerId { get; set; } = default!;
    public decimal TotalAmount { get; set; }
    public List<OrderItem> Items { get; set; } = [];

    // Populated by steps as they execute
    public string? PaymentId { get; set; }
    public string? ReservationId { get; set; }
    public string? ShipmentId { get; set; }
}

public sealed record OrderItem(string Sku, int Quantity);

/// <summary>
/// The saga definition: three steps with compensations.
/// </summary>
public sealed class OrderFulfillmentSaga : SagaDefinition<OrderSagaData>
{
    public OrderFulfillmentSaga()
    {
        Name = "OrderFulfillment";

        Step<ProcessPaymentStep>()
            .WithCompensation<RefundPaymentStep>()
            .WithRetries(2);

        Step<ReserveInventoryStep>()
            .WithCompensation<ReleaseInventoryStep>()
            .WithRetries(1);

        Step<CreateShipmentStep>()
            .WithCompensation<CancelShipmentStep>()
            .WithTimeout(TimeSpan.FromSeconds(30));
    }
}
