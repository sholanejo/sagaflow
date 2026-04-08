# ⚡ SagaFlow — Distributed Transaction Saga Orchestrator

A lightweight, production-ready **saga orchestrator** for .NET 8 that manages distributed transactions across microservices with automatic compensation (rollback) on failure.

![.NET 8](https://img.shields.io/badge/.NET-8.0-purple)
![License](https://img.shields.io/badge/license-MIT-green)
![Build](https://img.shields.io/github/actions/workflow/status/sholanejo/sagaflow/ci.yml?branch=main)

---

## Why This Exists

Distributed transactions are hard. When an operation spans multiple services (charge payment → reserve inventory → create shipment), any step can fail. You need a way to **undo what already succeeded** — that's the saga pattern.

Most saga examples are either too academic (state machine diagrams with no code) or buried inside massive frameworks. SagaFlow is **a focused library** you can drop into any .NET project with a clean builder API and real RabbitMQ transport.

## How It Works

```
Order Placed
    │
    ▼
┌─────────────────┐     ┌──────────────────┐     ┌─────────────────┐
│ 1. Process       │────▶│ 2. Reserve        │────▶│ 3. Create        │
│    Payment       │     │    Inventory      │     │    Shipment      │
│                  │     │                   │     │                  │
│ Compensate:      │     │ Compensate:       │     │ Compensate:      │
│ Refund Payment   │     │ Release Inventory │     │ Cancel Shipment  │
└─────────────────┘     └──────────────────┘     └─────────────────┘
    │                         │                        │
    │         ◄── On Failure, compensate in reverse ──┘
    │
    ▼
 Saga Complete ✓
```

If Step 3 fails, SagaFlow automatically runs compensations in reverse order: Release Inventory → Refund Payment. Every step, every failure, every compensation is logged and persisted.

## Quick Start

### Install

```bash
dotnet add package SagaFlow.Core
dotnet add package SagaFlow.Transport.RabbitMQ
dotnet add package SagaFlow.Persistence.EFCore
```

### Define a Saga

```csharp
public class OrderFulfillmentSaga : SagaDefinition<OrderSagaData>
{
    public OrderFulfillmentSaga()
    {
        Name = "OrderFulfillment";

        Step<ProcessPaymentStep>()
            .WithCompensation<RefundPaymentStep>();

        Step<ReserveInventoryStep>()
            .WithCompensation<ReleaseInventoryStep>();

        Step<CreateShipmentStep>()
            .WithCompensation<CancelShipmentStep>();
    }
}
```

### Define Steps

```csharp
public class ProcessPaymentStep : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(OrderSagaData data, CancellationToken ct)
    {
        // Call payment service
        var paymentId = await _paymentClient.ChargeAsync(data.CustomerId, data.TotalAmount);
        data.PaymentId = paymentId;
        return StepResult.Success();
    }
}

public class RefundPaymentStep : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(OrderSagaData data, CancellationToken ct)
    {
        await _paymentClient.RefundAsync(data.PaymentId!);
        return StepResult.Success();
    }
}
```

### Wire It Up

```csharp
builder.Services.AddSagaFlow(saga =>
{
    saga.UseRabbitMQ(options =>
    {
        options.Host = "localhost";
        options.Username = "guest";
        options.Password = "guest";
    });

    saga.UseEFCorePersistence(options =>
        options.UseNpgsql(connectionString));

    saga.AddSaga<OrderFulfillmentSaga>();
});
```

### Start a Saga

```csharp
app.MapPost("/api/orders", async (ISagaOrchestrator orchestrator, CreateOrderRequest request) =>
{
    var sagaId = await orchestrator.StartAsync<OrderFulfillmentSaga, OrderSagaData>(new OrderSagaData
    {
        OrderId = Guid.NewGuid(),
        CustomerId = request.CustomerId,
        TotalAmount = request.TotalAmount,
        Items = request.Items
    });

    return Results.Accepted($"/api/sagas/{sagaId}", new { sagaId });
});
```

## Architecture

```
┌──────────────────────────────────────────────────────────────┐
│                     SagaFlow.Core                            │
│  ┌──────────────┐  ┌───────────────┐  ┌─────────────────┐  │
│  │ SagaDefinition│  │ SagaOrchestrator│ │ CompensationEngine│ │
│  │ (Builder API) │  │ (State Machine)│  │ (Reverse Runner) │  │
│  └──────────────┘  └───────────────┘  └─────────────────┘  │
│  ┌──────────────┐  ┌───────────────┐                        │
│  │ ISagaStep<T> │  │ SagaInstance  │                        │
│  │ (Your Logic) │  │ (State + Log) │                        │
│  └──────────────┘  └───────────────┘                        │
└──────────────────────┬───────────────────┬──────────────────┘
                       │                   │
        ┌──────────────▼───┐   ┌──────────▼──────────┐
        │ Transport         │   │ Persistence          │
        │ (RabbitMQ)        │   │ (EF Core / PG)       │
        └──────────────────┘   └─────────────────────┘
```

## Project Structure

```
src/
├── SagaFlow.Core/                    → The library: orchestrator, builder, step abstractions
├── SagaFlow.Transport.RabbitMQ/      → RabbitMQ transport for cross-service communication
├── SagaFlow.Persistence.EFCore/      → EF Core saga state persistence
└── SagaFlow.Sample.API/              → Reference implementation: order fulfillment saga
tests/
└── SagaFlow.Core.Tests/              → Orchestrator and compensation tests
docs/
└── adr/                              → Architecture Decision Records
```

## Features

- **Automatic compensation** — on any step failure, all completed steps are compensated in reverse order
- **Persistent saga state** — every saga instance, step result, and compensation is stored in PostgreSQL
- **Retry with backoff** — failed steps can retry before triggering compensation
- **Builder API** — fluent, type-safe saga definitions
- **Transport agnostic** — RabbitMQ included, bring your own transport
- **Saga timeline** — query the full execution history of any saga instance
- **Idempotency** — built-in idempotency keys prevent duplicate step execution

## Sample: Order Fulfillment Saga

The included sample (`SagaFlow.Sample.API`) implements a complete order fulfillment flow:

```bash
docker compose up -d

# Start a saga
curl -X POST http://localhost:5300/api/orders \
  -H "Content-Type: application/json" \
  -d '{"customerId": "cust-123", "totalAmount": 99.99, "items": [{"sku": "WIDGET-1", "qty": 2}]}'

# Check saga status
curl http://localhost:5300/api/sagas/{sagaId}

# Force a failure (for testing compensation)
curl -X POST http://localhost:5300/api/orders \
  -H "Content-Type: application/json" \
  -d '{"customerId": "cust-123", "totalAmount": 99.99, "items": [{"sku": "OUT-OF-STOCK", "qty": 1}]}'
```

## License

MIT

---

Built by [Timothy Nejo](https://linkedin.com/in/shola-nejo) — Senior Software Engineer building resilient distributed systems.
