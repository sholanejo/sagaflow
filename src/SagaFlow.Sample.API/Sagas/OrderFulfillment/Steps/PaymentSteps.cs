using Microsoft.Extensions.Logging;
using SagaFlow.Core.Abstractions;

namespace SagaFlow.Sample.API.Sagas.OrderFulfillment.Steps;

public sealed class ProcessPaymentStep(
    ILogger<ProcessPaymentStep> logger) : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(
        OrderSagaData data, SagaStepContext context, CancellationToken ct)
    {
        logger.LogInformation(
            "Processing payment of {Amount:C} for customer {CustomerId}",
            data.TotalAmount, data.CustomerId);

        // Simulate payment gateway call
        await Task.Delay(200, ct);

        // Simulate failure for specific test scenarios
        if (data.CustomerId == "CARD-DECLINED")
        {
            return StepResult.Failure("Payment declined by card issuer.", shouldRetry: false);
        }

        // Payment succeeded — store the reference
        data.PaymentId = $"PAY-{Guid.NewGuid():N}"[..16];

        logger.LogInformation("Payment {PaymentId} processed successfully", data.PaymentId);

        return StepResult.Success(new Dictionary<string, object>
        {
            ["paymentId"] = data.PaymentId
        });
    }
}

public sealed class RefundPaymentStep(
    ILogger<RefundPaymentStep> logger) : ISagaStep<OrderSagaData>
{
    public async Task<StepResult> ExecuteAsync(
        OrderSagaData data, SagaStepContext context, CancellationToken ct)
    {
        logger.LogInformation("Refunding payment {PaymentId}", data.PaymentId);

        // Simulate refund API call
        await Task.Delay(150, ct);

        logger.LogInformation("Payment {PaymentId} refunded successfully", data.PaymentId);

        return StepResult.Success();
    }
}
