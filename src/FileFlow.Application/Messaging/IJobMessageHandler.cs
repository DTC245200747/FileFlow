namespace FileFlow.Application.Messaging;

public interface IJobMessageHandler
{
    Task<JobMessageHandlingResult> HandleAsync(FileProcessingMessage message, CancellationToken cancellationToken);
}

public enum JobMessageHandlingResult
{
    Started,
    NotReady,
    AlreadyHandled,
    Invalid,
    JobNotFound,
    FileNotFound
}
