namespace FileFlow.Worker;

/// <summary>ACK hoặc reject delivery; reject luôn gửi qua DLX thay vì requeue vô hạn.</summary>
public interface IMessageDeliveryAcknowledger
{
    Task AcknowledgeAsync(CancellationToken cancellationToken);
    Task RejectToDeadLetterAsync(CancellationToken cancellationToken);
}
