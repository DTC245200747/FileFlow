namespace FileFlow.Application.Messaging;

/// <summary>Publish chỉ hoàn tất khi broker xác nhận đã nhận message.</summary>
public interface IMessagePublisher
{
    Task PublishAsync(FileProcessingMessage message, CancellationToken cancellationToken);
}
