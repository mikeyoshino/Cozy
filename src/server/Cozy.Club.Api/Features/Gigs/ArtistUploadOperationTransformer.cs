namespace Cozy.Club.Api.Features.Gigs;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

// OpenAPI has one operation per HTTP method and path, even when MVC selects actions by content type.
internal sealed class ArtistUploadOperationTransformer : IOpenApiOperationTransformer
{
  public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
  {
    if (operation.OperationId is "club-artist-add" or "club-artist-edit" && operation.RequestBody is OpenApiRequestBody { Content: { } content })
    {
      content["multipart/form-data"] = new OpenApiMediaType
      {
        Schema = new OpenApiSchema
        {
          Type = JsonSchemaType.Object,
          Required = new HashSet<string> { "details", "image" },
          Properties = new Dictionary<string, IOpenApiSchema>
          {
            ["details"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "JSON-encoded ArtistDetails." },
            ["image"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary", Description = "JPG or PNG, up to 5 MiB." }
          }
        }
      };
    }

    return Task.CompletedTask;
  }
}
