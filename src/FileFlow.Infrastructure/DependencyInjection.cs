using FileFlow.Application.Interfaces;
using FileFlow.Infrastructure.Persistence;
using FileFlow.Infrastructure.Messaging;
using FileFlow.Infrastructure.Storage;
using FileFlow.Application.Messaging;
using FileFlow.Application.Services;
using FileFlow.Application.Processing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FileFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFileFlowInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string contentRootPath)
    {
        var connectionString = configuration.GetConnectionString("FileFlow");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Thiếu cấu hình ConnectionStrings:FileFlow.");

        services.AddDbContext<FileFlowDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IFileRepository, FileRepository>();
        services.AddScoped<IJobRepository, JobRepository>();
        services.AddScoped<IJobMessageRepository, JobMessageRepository>();
        services.AddScoped<IFileProcessingRepository, FileProcessingRepository>();
        services.AddScoped<IJobMessageHandler, JobMessageHandler>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IJobResultService, JobResultService>();
        services.AddScoped<JobFileProcessingService>();
        services.AddSingleton<IFileProcessor, ImageConvertProcessor>();
        services.AddSingleton<IFileProcessor, ThumbnailProcessor>();
        services.AddSingleton<IFileProcessor, ZipCompressProcessor>();
        services.AddSingleton<IFileProcessorFactory, FileProcessorFactory>();

        var configuredStorageRoot = configuration[$"{FileStorageOptions.SectionName}:RootPath"]
            ?? new FileStorageOptions().RootPath;
        var storageRoot = Path.IsPathRooted(configuredStorageRoot)
            ? configuredStorageRoot
            : Path.Combine(contentRootPath, configuredStorageRoot);
        services.AddSingleton<IFileStorage>(_ => new PhysicalFileStorage(storageRoot));
        return services;
    }
}
