namespace Cozy.Api.UnitTests.Features.Social;

using System.Text.Json;
using Cozy.Api.Features.Chat;
using Cozy.Api.Features.Parties;
using Cozy.Api.Features.Profiles;
using Cozy.Application;
using Cozy.Contracts.Features.Chat.GetConversation;
using Cozy.Contracts.Features.Chat.ReplaySocialWork;
using Cozy.Contracts.Features.Chat.Safety;
using Cozy.Contracts.Features.Parties.ChangeParty;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Contracts.Features.Parties.Queries;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class SocialRoutingTests
{
  [Fact]
  public void Party_creation_nonce_validation_rejects_empty_and_keeps_omission_valid()
  {
    var command = new CreatePartyCommand("Tonight", null, "Thonglor",
      new DateOnly(2026, 11, 28), new TimeOnly(20, 0), null, null, 2);
    var validator = new CreatePartyValidator();
    Assert.True(validator.Validate(command).IsValid);
    Assert.True(validator.Validate(command with { ClientCreationId = Guid.NewGuid() }).IsValid);
    var result = validator.Validate(command with { ClientCreationId = Guid.Empty });
    Assert.False(result.IsValid);
    Assert.Equal(nameof(CreatePartyCommand.ClientCreationId), Assert.Single(result.Errors).PropertyName);
  }

  [Fact]
  public void Party_creation_nonce_is_optional_and_round_trips_without_changing_the_existing_constructor()
  {
    var property = typeof(CreatePartyCommand).GetProperty("ClientCreationId");
    Assert.NotNull(property);
    Assert.Equal(typeof(Guid?), property.PropertyType);
    var constructors = typeof(CreatePartyCommand).GetConstructors();
    Assert.Equal(2, constructors.Length);
    Assert.Single(constructors, constructor => constructor.GetParameters().Length == 11);
    var extended = Assert.Single(constructors, constructor => constructor.GetParameters().Length == 12);
    var nonceParameter = extended.GetParameters()[^1];
    Assert.Equal("ClientCreationId", nonceParameter.Name);
    Assert.True(nonceParameter.IsOptional);
    Assert.Null(nonceParameter.DefaultValue);
    Assert.Single(extended.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonConstructorAttribute), false));
    const string legacyJson = """
      {"name":"Tonight","venueId":null,"location":"Thonglor","date":"2026-11-28","time":"20:00:00","endDate":null,"endTime":null,"capacity":2}
      """;
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var legacy = JsonSerializer.Deserialize<CreatePartyCommand>(legacyJson, options)!;
    Assert.Null(property.GetValue(legacy));
    var nonce = Guid.NewGuid();
    var request = JsonSerializer.Deserialize<CreatePartyCommand>(
      legacyJson[..^1] + ",\"clientCreationId\":\"" + nonce.ToString("D") + "\"}", options)!;
    Assert.Equal(nonce, Assert.IsType<Guid>(property.GetValue(request)));
    using var roundTrip = JsonDocument.Parse(JsonSerializer.Serialize(request, options));
    Assert.Equal(nonce, roundTrip.RootElement.GetProperty("clientCreationId").GetGuid());
  }

  [Fact]
  public void Every_reorganized_command_and_query_has_exactly_one_MediatR_handler()
  {
    var services = new ServiceCollection();
    services.AddApplication();
    foreach (var request in new[]
    {
      typeof(CreatePartyCommand), typeof(ChangePartyCommand), typeof(GetPartyQuery),
      typeof(ListPartiesQuery), typeof(GetPartyMembersQuery), typeof(BlockUserCommand),
      typeof(ReportUserCommand), typeof(GetConversationQuery), typeof(ReplaySocialWorkCommand)
    })
    {
      var response = request.GetInterfaces().Single(x => x.IsGenericType &&
        x.GetGenericTypeDefinition() == typeof(IRequest<>)).GenericTypeArguments[0];
      var registration = Assert.Single(services, x => x.ServiceType == typeof(IRequestHandler<,>).MakeGenericType(request, response));
      Assert.NotNull(registration.ImplementationType);
      Assert.Equal(typeof(DependencyInjection).Assembly, registration.ImplementationType!.Assembly);
    }
  }

  [Fact]
  public async Task Every_social_HTTP_endpoint_has_one_unique_name_and_one_action_route()
  {
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
    builder.Services.AddControllers().AddApplicationPart(typeof(ChatController).Assembly);
    await using var app = builder.Build();
    app.MapControllers();
    var controllers = new[]
    {
      typeof(ChatController), typeof(ChatImagesController), typeof(PushDevicesController),
      typeof(SocialModerationController), typeof(SocialRecoveryController), typeof(SocialSafetyController),
      typeof(PartiesController), typeof(ProfilePhotosController)
    }.ToHashSet();
    var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(x => x.Endpoints)
      .Where(x => x.Metadata.GetMetadata<ControllerActionDescriptor>() is { } action &&
        controllers.Contains(action.ControllerTypeInfo.AsType())).ToArray();

    Assert.Equal(39, endpoints.Length);
    var names = endpoints.Select(endpoint =>
    {
      var name = Assert.Single(endpoint.Metadata.GetOrderedMetadata<IEndpointNameMetadata>()).EndpointName;
      Assert.False(string.IsNullOrWhiteSpace(name));
      return name;
    }).ToArray();
    Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    Assert.All(endpoints.GroupBy(x => x.Metadata.GetRequiredMetadata<ControllerActionDescriptor>().MethodInfo),
      routes => Assert.Single(routes));
    var routes = endpoints.Select(endpoint =>
      endpoint.Metadata.GetRequiredMetadata<IEndpointNameMetadata>().EndpointName + "|" +
      Assert.Single(endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods) + " " +
      Assert.IsType<RouteEndpoint>(endpoint).RoutePattern.RawText).Order(StringComparer.Ordinal).ToArray();
    Assert.Equal(new[]
    {
      "chat.get-conversation|GET api/v1/chat/conversations/{conversationId:guid}",
      "chat.mark-read|POST api/v1/chat/conversations/{conversationId:guid}/read",
      "chat.get-receipts|GET api/v1/chat/conversations/{conversationId:guid}/receipts",
      "chat.list-conversations|GET api/v1/chat/conversations",
      "chat.get-messages|GET api/v1/chat/conversations/{conversationId:guid}/messages",
      "chat.start-direct|POST api/v1/chat/direct",
      "chat.send-message|POST api/v1/chat/conversations/{conversationId:guid}/messages",
      "chat.attachments.create|POST api/v1/chat/conversations/{conversationId:guid}/attachments",
      "chat.attachments.upload|PUT api/v1/chat/conversations/{conversationId:guid}/attachments/{id:guid}/content",
      "chat.attachments.complete|POST api/v1/chat/conversations/{conversationId:guid}/attachments/{id:guid}/complete",
      "chat.attachments.status|GET api/v1/chat/conversations/{conversationId:guid}/attachments/{id:guid}/status",
      "chat.attachments.retry|POST api/v1/chat/conversations/{conversationId:guid}/attachments/{id:guid}/retry",
      "chat.attachments.content|GET api/v1/chat/conversations/{conversationId:guid}/attachments/{id:guid}/content",
      "push.capability|GET api/v1/push/capability",
      "push.register-device|PUT api/v1/push/devices",
      "push.remove-device|DELETE api/v1/push/devices/{installationId:guid}",
      "chat.moderation.list-reports|GET api/v1/moderation/social/reports",
      "chat.moderation.decide-report|POST api/v1/moderation/social/reports/{id:guid}/{operation}",
      "chat.moderation.get-evidence|GET api/v1/moderation/social/reports/{id:guid}/evidence",
      "chat.moderation.get-evidence-image|GET api/v1/moderation/social/reports/{id:guid}/evidence/image",
      "chat.moderation.replay-social-work|POST api/v1/moderation/social/recovery/replay",
      "chat.block-user|POST api/v1/chat/blocks",
      "chat.report-user|POST api/v1/chat/reports",
      "parties.create|POST api/v1/parties",
      "parties.list|GET api/v1/parties",
      "parties.get|GET api/v1/parties/{partyId:guid}",
      "parties.get-members|GET api/v1/parties/{partyId:guid}/members",
      "parties.get-requests|GET api/v1/parties/{partyId:guid}/requests",
      "parties.request-membership|POST api/v1/parties/{partyId:guid}/requests",
      "parties.decide-request|POST api/v1/parties/{partyId:guid}/requests/{userId:guid}/{operation}",
      "parties.change|POST api/v1/parties/{partyId:guid}/{operation}",
      "profiles.photos.create-upload|POST api/v1/profiles/me/photos/uploads",
      "profiles.photos.upload|PUT api/v1/profiles/me/photos/{id:guid}/content",
      "profiles.photos.complete|POST api/v1/profiles/me/photos/{id:guid}/complete",
      "profiles.photos.status|GET api/v1/profiles/me/photos/{id:guid}/status",
      "profiles.photos.retry|POST api/v1/profiles/me/photos/{id:guid}/retry",
      "profiles.photos.publish|POST api/v1/profiles/me/photos/{id:guid}/publish",
      "profiles.photos.remove|DELETE api/v1/profiles/me/photos/{id:guid}",
      "profiles.photos.content|GET api/v1/profiles/photos/{id:guid}/content"
    }.Order(StringComparer.Ordinal).ToArray(), routes);
  }
}
