using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SagaFlow.Core;
using SagaFlow.Core.Abstractions;

namespace SagaFlow.Transport.RabbitMQ;

public sealed class RabbitMqSettings
{
    public string Host { get; set; } = "localhost";
    public string Username { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public int Port { get; set; } = 5672;
}

public sealed class RabbitMqSagaTransport : ISagaTransport, IAsyncDisposable
{
    private readonly IConnection _connection;
    private readonly IChannel _channel;
    private readonly ILogger<RabbitMqSagaTransport> _logger;

    private RabbitMqSagaTransport(IConnection connection, IChannel channel, ILogger<RabbitMqSagaTransport> logger)
    {
        _connection = connection;
        _channel = channel;
        _logger = logger;
    }

    public static async Task<RabbitMqSagaTransport> CreateAsync(
        IOptions<RabbitMqSettings> settings, ILogger<RabbitMqSagaTransport> logger)
    {
        var config = settings.Value;
        var factory = new ConnectionFactory
        {
            HostName = config.Host,
            UserName = config.Username,
            Password = config.Password,
            Port = config.Port
        };

        var connection = await factory.CreateConnectionAsync();
        var channel = await connection.CreateChannelAsync();
        return new RabbitMqSagaTransport(connection, channel, logger);
    }

    public async Task PublishAsync(string exchange, string routingKey, object message, CancellationToken ct = default)
    {
        await _channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

        var json = JsonSerializer.Serialize(message);
        var body = Encoding.UTF8.GetBytes(json);
        var props = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = Guid.NewGuid().ToString()
        };

        await _channel.BasicPublishAsync(exchange, routingKey, mandatory: false, props, body, ct);
        _logger.LogInformation("Published saga event to {Exchange}/{RoutingKey}", exchange, routingKey);
    }

    public async Task SubscribeAsync(string queue, string exchange, string routingKey,
        Func<string, CancellationToken, Task> handler, CancellationToken ct = default)
    {
        await _channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await _channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await _channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: ct);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var body = Encoding.UTF8.GetString(ea.Body.ToArray());
                await handler(body, ct);
                await _channel.BasicAckAsync(ea.DeliveryTag, false, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing saga message from {Queue}", queue);
                await _channel.BasicNackAsync(ea.DeliveryTag, false, true, ct);
            }
        };

        await _channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer, cancellationToken: ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _channel.CloseAsync();
        await _connection.CloseAsync();
    }
}

public static class RabbitMqTransportExtensions
{
    public static SagaFlowBuilder UseRabbitMQ(
        this SagaFlowBuilder builder,
        Action<RabbitMqSettings> configure)
    {
        builder.Services.Configure(configure);
        builder.Services.AddSingleton<ISagaTransport>(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<RabbitMqSettings>>();
            var logger = sp.GetRequiredService<ILogger<RabbitMqSagaTransport>>();
            return RabbitMqSagaTransport.CreateAsync(settings, logger).GetAwaiter().GetResult();
        });
        return builder;
    }
}
