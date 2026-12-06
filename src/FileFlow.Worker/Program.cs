using FileFlow.Worker;
using FileFlow.Application.Services;
using FileFlow.Infrastructure;
using FileFlow.Infrastructure.Messaging;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddFileFlowInfrastructure(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddFileFlowMessaging(builder.Configuration);
builder.Services.Configure<OutboxPublisherOptions>(builder.Configuration.GetSection(OutboxPublisherOptions.SectionName));
builder.Services.AddScoped<OutboxPublishingService>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
