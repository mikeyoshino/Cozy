using Cozy.Infrastructure;
using Cozy.Workers.Media;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
builder.Services.AddMediaWorkerInfrastructure(builder.Configuration);
builder.Services.AddSingleton<ImageProcessor>();
builder.Services.AddHostedService<MediaWorker>();
await builder.Build().RunAsync();
