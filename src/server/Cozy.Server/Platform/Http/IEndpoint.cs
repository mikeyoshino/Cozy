namespace Cozy.Platform.Http;

/// <summary>One HTTP endpoint per use case. Discovered by assembly scan at startup.</summary>
public interface IEndpoint
{
  void Map(IEndpointRouteBuilder app);
}
