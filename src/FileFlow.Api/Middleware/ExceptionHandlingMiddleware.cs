using FileFlow.Api.DTOs;
using FileFlow.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FileFlow.Api.Middleware;

public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (FileFlowException exception)
        {
            await WriteErrorAsync(context, exception.StatusCode, exception.Code, exception.Message);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            await WriteErrorAsync(context, StatusCodes.Status413PayloadTooLarge, "file_too_large", "Request vượt quá dung lượng tối đa được cấu hình.");
        }
        catch (DbUpdateException exception)
        {
            logger.LogError(exception, "Lỗi khi lưu metadata tệp vào database.");
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, "database_error", "Không thể lưu thông tin tệp vào database.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client đã ngắt kết nối, không ghi thêm response vào connection đã đóng.
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Lỗi không xử lý được khi thực hiện request {Method} {Path}.", context.Request.Method, context.Request.Path);
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, "internal_server_error", "Đã xảy ra lỗi hệ thống.");
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, int statusCode, string code, string message)
    {
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(new ApiErrorResponse(code, message), context.RequestAborted);
    }
}
