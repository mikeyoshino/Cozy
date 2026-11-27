using Cozy.Infrastructure;
using Cozy.Observability;
using Cozy.Workers.Media;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
builder.AddCozyObservability("cozy-media-worker", typeof(Program).Assembly);
builder.Services.AddMediaWorkerInfrastructure(builder.Configuration);
builder.Services.AddSingleton<ImageProcessor>();
builder.Services.AddHostedService<MediaWorker>();
await builder.Build().RunAsync();
