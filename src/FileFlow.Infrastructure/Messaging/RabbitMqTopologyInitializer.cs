using RabbitMQ.Client;

namespace FileFlow.Infrastructure.Messaging;

/// <summary>Khai báo toàn bộ topology tại một nơi; declare bền và lặp lại an toàn.</summary>
public sealed class RabbitMqTopologyInitializer(RabbitMqOptions options)
{
    public async Task InitializeAsync(IConnection connection, CancellationToken cancellationToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(options.Exchange, options.ExchangeType,
            durable: true, autoDelete: false, arguments: null, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(options.DeadLetterExchange, ExchangeType.Direct,
            durable: true, autoDelete: false, arguments: null, cancellationToken: cancellationToken);

        var deadLetterArguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = options.DeadLetterExchange,
            ["x-dead-letter-routing-key"] = options.DeadLetterRoutingKey
        };
        await channel.QueueDeclareAsync(options.Queue, durable: true, exclusive: false,
            autoDelete: false, arguments: deadLetterArguments, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(options.DeadLetterQueue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: cancellationToken);

        await channel.QueueBindAsync(options.Queue, options.Exchange, options.RoutingKey,
            arguments: null, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(options.DeadLetterQueue, options.DeadLetterExchange,
            options.DeadLetterRoutingKey, arguments: null, cancellationToken: cancellationToken);
    }
}
