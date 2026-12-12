using System.Text.Json;
using System.Text.Json.Serialization;
using FileFlow.Domain.Entities;

namespace FileFlow.Application.Messaging;

/// <summary>Contract ổn định giữa API publisher và Worker consumer trong giai đoạn sau.</summary>
public sealed record FileProcessingMessage(
    [property: JsonRequired] int Version,
    [property: JsonRequired] Guid MessageId,
    [property: JsonRequired] Guid JobId,
    [property: JsonRequired] Guid FileId,
    [property: JsonRequired] JobType JobType,
    [property: JsonRequired] JsonElement? Parameters,
    [property: JsonRequired] DateTime CreatedAtUtc,
    string? CorrelationId);
