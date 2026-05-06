using Microsoft.EntityFrameworkCore;
using SagaFlow.Core;
using SagaFlow.Core.Abstractions;
using SagaFlow.Persistence.EFCore;
using SagaFlow.Sample.API.Sagas.OrderFulfillment;
using SagaFlow.Sample.API.Sagas.OrderFulfillment.Steps;

var builder = WebApplication.CreateBuilder(args);

// ── Register all saga steps for DI ──────────────────────────
builder.Services.AddTransient<ISagaStep<OrderSagaData>, ProcessPaymentStep>();
builder.Services.AddTransient<ISagaStep<OrderSagaData>, RefundPaymentStep>();
builder.Services.AddTransient<ISagaStep<OrderSagaData>, ReserveInventoryStep>();
builder.Services.AddTransient<ISagaStep<OrderSagaData>, ReleaseInventoryStep>();
builder.Services.AddTransient<ISagaStep<OrderSagaData>, CreateShipmentStep>();
builder.Services.AddTransient<ISagaStep<OrderSagaData>, CancelShipmentStep>();

// Register steps by their concrete type too (orchestrator resolves by Type)
builder.Services.AddTransient<ProcessPaymentStep>();
builder.Services.AddTransient<RefundPaymentStep>();
builder.Services.AddTransient<ReserveInventoryStep>();
builder.Services.AddTransient<ReleaseInventoryStep>();
builder.Services.AddTransient<CreateShipmentStep>();
builder.Services.AddTransient<CancelShipmentStep>();

// ── SagaFlow ────────────────────────────────────────────────
builder.Services.AddSagaFlow(saga =>
{
    saga.UseEFCorePersistence(options =>
        options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

    saga.AddSaga<OrderFulfillmentSaga>();
});

// ── API ─────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "SagaFlow Sample — Order Fulfillment", Version = "v1" });
});

builder.Services.AddHealthChecks()
    .AddNpgSql(builder.Configuration.GetConnectionString("DefaultConnection")!);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapHealthChecks("/health");

// ── Auto-create tables ──────────────────────────────────────
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<SagaDbContext>();
    await db.Database.EnsureCreatedAsync();
}

await app.RunAsync();
