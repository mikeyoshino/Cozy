namespace Cozy.Application;

using Cozy.Application.Common.Behaviors;
using FluentValidation;

public static class DependencyInjection
{
  public static IServiceCollection AddApplication(this IServiceCollection services, Func<Type, bool>? handlerFilter = null)
  {
    ValidatorOptions.Global.LanguageManager.Culture = System.Globalization.CultureInfo.GetCultureInfo("en");

    services.AddMediatR(configuration =>
    {
      if (handlerFilter is not null)
      {
        configuration.TypeEvaluator = handlerFilter;
      }

      configuration.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
      configuration.AddOpenBehavior(typeof(LoggingBehavior<,>));
      configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
    });

    // Validators live next to the command/query they validate, in this assembly.
    services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

    return services;
  }
}
