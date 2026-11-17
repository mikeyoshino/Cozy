namespace Cozy.Platform.Http;

public static class EndpointExtensions
{
  public static IEndpointRouteBuilder MapEndpoints(this IEndpointRouteBuilder app)
  {
    var endpointTypes = typeof(IEndpoint).Assembly
      .DefinedTypes
      .Where(type => type is { IsAbstract: false, IsInterface: false } && typeof(IEndpoint).IsAssignableFrom(type));

    foreach (var endpointType in endpointTypes)
    {
      ((IEndpoint)Activator.CreateInstance(endpointType)!).Map(app);
    }

    return app;
  }
}
