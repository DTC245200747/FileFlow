using FileFlow.Application.Messaging;

namespace FileFlow.Application.Interfaces;

public interface IJobMessageRepository
{
    Task<JobMessageHandlingResult> TryStartProcessingAsync(
        FileProcessingMessage message,
        CancellationToken cancellationToken);
}
