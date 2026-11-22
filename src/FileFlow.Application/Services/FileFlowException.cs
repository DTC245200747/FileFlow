namespace FileFlow.Application.Services;

public sealed class FileFlowException(string code, string message, int statusCode) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}
