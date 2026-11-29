namespace FileFlow.Application.Services;

public sealed class JobOptions
{
    public const string SectionName = "Jobs";
    public int DefaultMaxRetries { get; set; } = 3;
}
