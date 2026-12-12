namespace FileFlow.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public int ConnectionTimeoutSeconds { get; set; } = 5;
    public int PublishTimeoutSeconds { get; set; } = 10;
    public int RecoveryIntervalSeconds { get; set; } = 5;
    public int HeartbeatSeconds { get; set; } = 30;
    public ushort PrefetchCount { get; set; } = 8;
    public ushort ConsumerConcurrency { get; set; } = 4;
    public int PendingJobWaitAttempts { get; set; } = 5;
    public int PendingJobWaitDelayMilliseconds { get; set; } = 100;
    public int ReconnectDelaySeconds { get; set; } = 5;
    public string Exchange { get; set; } = "fileflow.exchange";
    public string ExchangeType { get; set; } = "direct";
    public string Queue { get; set; } = "fileflow.jobs";
    public string RoutingKey { get; set; } = "file.process";
    public string DeadLetterExchange { get; set; } = "fileflow.dlx";
    public string DeadLetterQueue { get; set; } = "fileflow.failed";
    public string DeadLetterRoutingKey { get; set; } = "file.process.failed";
    public string ClientName { get; set; } = "FileFlow Outbox Publisher";
}
