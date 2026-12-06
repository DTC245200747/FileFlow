using FileFlow.Api.DTOs;
using FileFlow.Api.Middleware;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Services;
using FileFlow.Infrastructure;
using FileFlow.Infrastructure.Messaging;
using FileFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

var maxUploadSizeBytes = builder.Configuration.GetValue<long>(
    $"{FileUploadOptions.SectionName}:MaxFileSizeBytes", 20 * 1024 * 1024);
if (maxUploadSizeBytes <= 0 || maxUploadSizeBytes > long.MaxValue - 1024 * 1024)
    throw new InvalidOperationException("FileUpload:MaxFileSizeBytes phải lớn hơn 0 và nằm trong giới hạn hợp lệ.");

// Cho phép phần overhead của multipart ngoài kích thước tối đa của nội dung tệp.
var maxRequestSizeBytes = maxUploadSizeBytes + 1024 * 1024;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxRequestSizeBytes);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = maxRequestSizeBytes);

builder.Services.Configure<FileUploadOptions>(builder.Configuration.GetSection(FileUploadOptions.SectionName));
builder.Services.Configure<JobOptions>(builder.Configuration.GetSection(JobOptions.SectionName));
builder.Services.AddScoped<IFileManagementService, FileManagementService>();
builder.Services.AddScoped<IJobManagementService, JobManagementService>();
builder.Services.AddFileFlowInfrastructure(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddFileFlowMessaging(builder.Configuration);

builder.Services.AddControllers().AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(
        new ApiErrorResponse("invalid_request", "Dữ liệu request không hợp lệ."));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();
app.MapGet("/health", async (FileFlowDbContext dbContext,
    IRabbitMqConnectionProvider rabbitMq, CancellationToken cancellationToken) =>
{
    var postgresHealthy = false;
    try
    {
        postgresHealthy = await dbContext.Database.CanConnectAsync(cancellationToken);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw;
    }
    catch
    {
        // Báo trạng thái DB thay vì trả stack trace hoặc để health endpoint thành 500.
    }
    var rabbitHealthy = false;
    try
    {
        rabbitHealthy = (await rabbitMq.GetConnectionAsync(cancellationToken)).IsOpen;
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw;
    }
    catch
    {
        // Health endpoint chỉ trả trạng thái, không đưa chi tiết connection hay credentials ra response.
    }

    var healthy = postgresHealthy && rabbitHealthy;
    return Results.Json(new
    {
        status = healthy ? "Healthy" : "Unhealthy",
        checks = new
        {
            api = "Healthy",
            postgresql = postgresHealthy ? "Healthy" : "Unhealthy",
            rabbitmq = rabbitHealthy ? "Healthy" : "Unhealthy"
        }
    }, statusCode: healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});

app.Run();

public partial class Program { }
