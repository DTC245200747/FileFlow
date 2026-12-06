using System.Text.Json;
using FileFlow.Domain.Entities;

namespace FileFlow.Application.Messaging;

/// <summary>Contract ổn định giữa API publisher và Worker consumer trong giai đoạn sau.</summary>
public sealed record FileProcessingMessage(
    int Version,
    Guid MessageId,
    Guid JobId,
    Guid FileId,
    JobType JobType,
    JsonElement? Parameters,
    DateTime CreatedAtUtc,
    string? CorrelationId);
