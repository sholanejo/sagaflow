using Microsoft.AspNetCore.Mvc;
using SagaFlow.Core.Abstractions;
using SagaFlow.Sample.API.Sagas.OrderFulfillment;

namespace SagaFlow.Sample.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class OrdersController(ISagaOrchestrator orchestrator) : ControllerBase
{
    /// <summary>Start an order fulfillment saga.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        var sagaId = await orchestrator.StartAsync<OrderFulfillmentSaga, OrderSagaData>(
            new OrderSagaData
            {
                OrderId = Guid.NewGuid(),
                CustomerId = request.CustomerId,
                TotalAmount = request.TotalAmount,
                Items = request.Items.Select(i => new OrderItem(i.Sku, i.Qty)).ToList()
            }, ct);

        return Accepted($"/api/sagas/{sagaId}", new { sagaId });
    }
}

[ApiController]
[Route("api/[controller]")]
public sealed class SagasController(ISagaOrchestrator orchestrator) : ControllerBase
{
    /// <summary>Get the full status and timeline of a saga.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetStatus(Guid id, CancellationToken ct)
    {
        var status = await orchestrator.GetStatusAsync(id, ct);
        return status is not null ? Ok(status) : NotFound();
    }
}

public sealed record CreateOrderRequest(
    string CustomerId,
    decimal TotalAmount,
    List<CreateOrderRequest.ItemDto> Items)
{
    public sealed record ItemDto(string Sku, int Qty);
}
