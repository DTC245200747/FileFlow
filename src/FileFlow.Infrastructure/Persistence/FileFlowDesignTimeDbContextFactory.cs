using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.UserSecrets;

namespace FileFlow.Infrastructure.Persistence;

/// <summary>Cho phép dotnet-ef tạo migration mà không cần khởi động API.</summary>
public sealed class FileFlowDesignTimeDbContextFactory : IDesignTimeDbContextFactory<FileFlowDbContext>
{
    public FileFlowDbContext CreateDbContext(string[] args)
    {
        var apiAssembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => assembly.GetName().Name == "FileFlow.Api")
            ?? Assembly.Load("FileFlow.Api");
        var userSecrets = new ConfigurationBuilder();
        if (apiAssembly.GetCustomAttribute<UserSecretsIdAttribute>() is not null)
            userSecrets.AddUserSecrets(apiAssembly, optional: true);

        var secrets = userSecrets.Build();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__FileFlow")
            ?? secrets.GetConnectionString("FileFlow")
            ?? "Host=localhost;Port=5432;Database=fileflow_db;Username=fileflow_user";
        var options = new DbContextOptionsBuilder<FileFlowDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new FileFlowDbContext(options);
    }
}
