using RabbitMQ.Client;
using Microsoft.Extensions.Logging;

namespace FileFlow.Infrastructure.Messaging;

/// <summary>Giữ một connection lâu dài; chỉ tạo connection mới sau khi kết nối hiện tại bị đóng.</summary>
public sealed class RabbitMqConnectionProvider(
    RabbitMqOptions options,
    RabbitMqTopologyInitializer topology,
    ILogger<RabbitMqConnectionProvider> logger) : IRabbitMqConnectionProvider, IAsyncDisposable
{
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private IConnection? _connection;

    public async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        await _connectionLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection?.IsOpen == true) return _connection;
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            if (string.IsNullOrWhiteSpace(options.UserName) || string.IsNullOrWhiteSpace(options.Password))
                throw new InvalidOperationException("Thiếu RabbitMQ:UserName hoặc RabbitMQ:Password; hãy cấu hình User Secrets/Environment Variables.");

            var factory = new ConnectionFactory
            {
                HostName = options.HostName,
                Port = options.Port,
                VirtualHost = options.VirtualHost,
                UserName = options.UserName,
                Password = options.Password,
                ClientProvidedName = options.ClientName,
                RequestedConnectionTimeout = TimeSpan.FromSeconds(options.ConnectionTimeoutSeconds),
                ContinuationTimeout = TimeSpan.FromSeconds(options.PublishTimeoutSeconds),
                RequestedHeartbeat = TimeSpan.FromSeconds(options.HeartbeatSeconds),
                NetworkRecoveryInterval = TimeSpan.FromSeconds(options.RecoveryIntervalSeconds),
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true
            };

            IConnection? connection = null;
            try
            {
                connection = await factory.CreateConnectionAsync(cancellationToken);
                connection.ConnectionShutdownAsync += (_, args) =>
                {
                    logger.LogWarning("Kết nối RabbitMQ bị đóng. Code={Code}, Initiator={Initiator}.",
                        args.ReplyCode, args.Initiator);
                    return Task.CompletedTask;
                };
                await topology.InitializeAsync(connection, cancellationToken);
                _connection = connection;
                logger.LogInformation("Đã kết nối RabbitMQ và khai báo topology. Host={HostName}, VirtualHost={VirtualHost}.",
                    options.HostName, options.VirtualHost);
                return connection;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (connection is not null) await connection.DisposeAsync();
                throw;
            }
            catch (Exception exception)
            {
                if (connection is not null) await connection.DisposeAsync();
                logger.LogWarning("Không thể kết nối/khai báo topology RabbitMQ. ErrorType={ErrorType}.", exception.GetType().Name);
                throw;
            }
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
        _connectionLock.Dispose();
    }
}
