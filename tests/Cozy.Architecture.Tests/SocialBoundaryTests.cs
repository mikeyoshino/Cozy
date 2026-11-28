namespace Cozy.Architecture.Tests;

using System.Reflection;
using Cozy.Contracts.Common;
using Xunit;

public sealed class SocialBoundaryTests
{
  private static Assembly ContractsAssembly => typeof(ApiErrorAttribute).Assembly;

  [Fact]
  public void Social_contracts_exist_in_the_expected_feature_namespaces()
  {
    foreach (var typeName in new[]
             {
               "Cozy.Contracts.Features.Profiles.OwnProfileDto",
               "Cozy.Contracts.Features.Profiles.PublicProfileDto",
               "Cozy.Contracts.Features.Profiles.DiscoveryPage",
               "Cozy.Contracts.Features.Chat.MessageDto",
               "Cozy.Contracts.Features.Chat.MessagePage",
               "Cozy.Contracts.Features.Chat.ConversationDto",
               "Cozy.Contracts.Features.Chat.ConversationPage",
               "Cozy.Contracts.Features.Chat.ReadReceiptDto",
               "Cozy.Contracts.Features.Chat.ReceiptMemberDto",
               "Cozy.Contracts.Features.Chat.ReceiptPage",
               "Cozy.Contracts.Features.Chat.AttachmentUploadDto",
               "Cozy.Contracts.Features.Chat.AttachmentStatusDto",
               "Cozy.Contracts.Features.Chat.AttachmentContentPermit",
               "Cozy.Contracts.Features.Chat.ModerationReportDto",
               "Cozy.Contracts.Features.Chat.ModerationPage",
               "Cozy.Contracts.Features.Chat.OperationReceipt",
               "Cozy.Contracts.Features.Chat.SocialInvalidation",
               "Cozy.Contracts.Features.Chat.SocialRealtimeEvents",
               "Cozy.Contracts.Features.Parties.PartyDto",
               "Cozy.Contracts.Features.Parties.PartyPage",
               "Cozy.Contracts.Features.Parties.PartyMemberDto",
               "Cozy.Contracts.Features.Parties.PartyMemberPage",
               "Cozy.Contracts.Features.Push.PushCapabilityDto",
               "Cozy.Contracts.Features.Push.PushDeviceDto",
               "Cozy.Contracts.Features.Profiles.ProfilesErrorCode",
               "Cozy.Contracts.Features.Chat.ChatErrorCode",
               "Cozy.Contracts.Features.Parties.PartiesErrorCode",
               "Cozy.Contracts.Features.Push.PushErrorCode",
             })
    {
      Assert.NotNull(ContractsAssembly.GetType(typeName, throwOnError: false));
    }
  }

  [Fact]
  public void Profile_and_realtime_contracts_keep_private_fields_out_of_public_payloads()
  {
    var ownProfileType = RequireType("Cozy.Contracts.Features.Profiles.OwnProfileDto");
    var publicProfileType = RequireType("Cozy.Contracts.Features.Profiles.PublicProfileDto");
    var invalidationType = RequireType("Cozy.Contracts.Features.Chat.SocialInvalidation");

    Assert.Equal(typeof(DateOnly?), ownProfileType.GetProperty("BirthDate")?.PropertyType);
    Assert.Null(publicProfileType.GetProperty("BirthDate"));
    Assert.Null(publicProfileType.GetProperty("Email"));
    Assert.Null(publicProfileType.GetProperty("Phone"));
    Assert.Null(publicProfileType.GetProperty("Password"));
    Assert.Null(publicProfileType.GetProperty("Token"));

    Assert.NotNull(invalidationType.GetProperty("ConversationId"));
    Assert.NotNull(invalidationType.GetProperty("HighWaterSequence"));
    Assert.NotNull(invalidationType.GetProperty("Version"));
    Assert.NotNull(invalidationType.GetProperty("Kind"));
    Assert.Null(invalidationType.GetProperty("Text"));
    Assert.Null(invalidationType.GetProperty("ImageBytes"));
    Assert.Null(invalidationType.GetProperty("PhotoBytes"));
    Assert.Null(invalidationType.GetProperty("RawUrl"));
  }

  [Fact]
  public void Party_and_chat_contracts_use_long_for_capacities_counts_and_sequences()
  {
    var partyType = RequireType("Cozy.Contracts.Features.Parties.PartyDto");
    var messageType = RequireType("Cozy.Contracts.Features.Chat.MessageDto");
    var messagePageType = RequireType("Cozy.Contracts.Features.Chat.MessagePage");
    var receiptType = RequireType("Cozy.Contracts.Features.Chat.ReadReceiptDto");
    var invalidationType = RequireType("Cozy.Contracts.Features.Chat.SocialInvalidation");

    Assert.Equal(typeof(long), partyType.GetProperty("Capacity")?.PropertyType);
    Assert.Equal(typeof(long), partyType.GetProperty("ApprovedCount")?.PropertyType);
    Assert.Equal(typeof(long), messageType.GetProperty("Sequence")?.PropertyType);
    Assert.Equal(typeof(long), messagePageType.GetProperty("HighWaterSequence")?.PropertyType);
    Assert.Equal(typeof(long), receiptType.GetProperty("Sequence")?.PropertyType);
    Assert.Equal(typeof(long), invalidationType.GetProperty("HighWaterSequence")?.PropertyType);
  }

  [Fact]
  public void Social_error_codes_are_unique_and_have_expected_http_metadata()
  {
    var profiles = RequireType("Cozy.Contracts.Features.Profiles.ProfilesErrorCode");
    var chat = RequireType("Cozy.Contracts.Features.Chat.ChatErrorCode");
    var parties = RequireType("Cozy.Contracts.Features.Parties.PartiesErrorCode");
    var push = RequireType("Cozy.Contracts.Features.Push.PushErrorCode");
    var socialEnums = new[] { profiles, chat, parties, push };

    var existingValues = ContractsAssembly
      .GetTypes()
      .Where(type => type.IsEnum && type.Name.EndsWith("ErrorCode", StringComparison.Ordinal))
      .Except(socialEnums)
      .SelectMany(type => Enum.GetValues(type).Cast<object>().Select(Convert.ToInt32))
      .ToHashSet();

    var expectedStatuses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
      ["ProfileIncomplete"] = 422,
      ["ProfileVersionConflict"] = 409,
      ["InvalidGenre"] = 422,
      ["ConversationNotFound"] = 404,
      ["IntroductionWaiting"] = 409,
      ["IntroductionTextOnly"] = 422,
      ["Blocked"] = 403,
      ["IdempotencyConflict"] = 409,
      ["AttachmentUnavailable"] = 503,
      ["ReadSequenceInvalid"] = 422,
      ["PartyNotFound"] = 404,
      ["PartyClosed"] = 409,
      ["PartyFull"] = 409,
      ["AgeIneligible"] = 403,
      ["PushUnconfigured"] = 503,
      ["DeviceRevisionConflict"] = 409
    };

    foreach (var enumType in socialEnums)
    {
      foreach (var field in enumType.GetFields(BindingFlags.Public | BindingFlags.Static))
      {
        var value = Convert.ToInt32(field.GetValue(null));
        Assert.DoesNotContain(value, existingValues);

        var metadata = field.GetCustomAttribute<ApiErrorAttribute>();
        Assert.NotNull(metadata);
        Assert.True(expectedStatuses.TryGetValue(field.Name, out var expectedStatus),
          $"Unexpected error name: {field.Name}");
        Assert.Equal(expectedStatus, metadata!.Status);
      }
    }
  }

  private static Type RequireType(string fullName) =>
    ContractsAssembly.GetType(fullName, throwOnError: false)
    ?? throw new Xunit.Sdk.XunitException($"Missing contract type: {fullName}");
}
