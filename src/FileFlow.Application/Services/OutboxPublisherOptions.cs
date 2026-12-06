namespace FileFlow.Application.Services;

public sealed class OutboxPublisherOptions
{
    public const string SectionName = "OutboxPublisher";
    public int BatchSize { get; set; } = 10;
    public int PollIntervalSeconds { get; set; } = 2;
    public int LeaseDurationSeconds { get; set; } = 180;
    public int MaxRetries { get; set; } = 10;
    public int BaseRetryDelaySeconds { get; set; } = 2;
    public int MaxRetryDelaySeconds { get; set; } = 300;
}
