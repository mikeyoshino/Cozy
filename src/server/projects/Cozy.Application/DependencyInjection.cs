namespace Cozy;

using Cozy.Platform.Http;
using Cozy.Platform.Logging;
using Cozy.Platform.Validation;

public static class ApplicationDependencyInjection
{
  public static IServiceCollection AddApplication(this IServiceCollection services)
  {
    services.AddMediatR(configuration =>
    {
      configuration.RegisterServicesFromAssembly(typeof(ApplicationDependencyInjection).Assembly);
      configuration.AddOpenBehavior(typeof(LoggingBehavior<,>));
      configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
    });

    // Validators live next to the request they validate, in the contracts assembly.
    services.AddValidatorsFromAssembly(typeof(Result<>).Assembly, includeInternalTypes: true);

    return services;
  }
}
