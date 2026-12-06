using System.Text.Json;
using System.Text.Json.Serialization;

namespace FileFlow.Application.Messaging;

public sealed class SystemTextJsonMessageSerializer : IMessageSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = CreateOptions();

    public string Serialize<TMessage>(TMessage message) =>
        JsonSerializer.Serialize(message, JsonOptions);

    public TMessage Deserialize<TMessage>(string payload) =>
        JsonSerializer.Deserialize<TMessage>(payload, JsonOptions)
        ?? throw new JsonException("Message payload không được rỗng.");

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
