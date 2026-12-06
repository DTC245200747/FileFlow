namespace FileFlow.Application.Messaging;

public interface IMessageSerializer
{
    string Serialize<TMessage>(TMessage message);
    TMessage Deserialize<TMessage>(string payload);
}
