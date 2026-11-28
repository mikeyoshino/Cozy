namespace Cozy.Application;

using Cozy.Application.Common.Behaviors;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Contracts.Features.Profiles.GetOwnProfile;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Contracts.Features.Profiles.GetPublicProfile;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;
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
    services.AddScoped<IValidator<LoginEmailCommand>, LoginEmailValidator>();
    services.AddScoped<IValidator<RegisterEmailCommand>, RegisterEmailValidator>();
    services.AddScoped<IValidator<RequestOtpCommand>, RequestOtpValidator>();
    services.AddScoped<IValidator<VerifyOtpCommand>, VerifyOtpValidator>();
    services.AddScoped<IValidator<GetOwnProfileQuery>, GetOwnProfileValidator>();
    services.AddScoped<IValidator<UpdateOwnProfileCommand>, UpdateOwnProfileValidator>();
    services.AddScoped<IValidator<DiscoverProfilesQuery>, DiscoverProfilesValidator>();
    services.AddScoped<IValidator<GetPublicProfileQuery>, GetPublicProfileValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.StartDirect.StartDirectCommand>, Cozy.Contracts.Features.Chat.StartDirect.StartDirectValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.SendMessage.SendMessageCommand>, Cozy.Contracts.Features.Chat.SendMessage.SendMessageValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.GetMessages.GetMessagesQuery>, Cozy.Contracts.Features.Chat.GetMessages.GetMessagesValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.ListConversations.ListConversationsQuery>, Cozy.Contracts.Features.Chat.ListConversations.ListConversationsValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.MarkRead.MarkReadCommand>, Cozy.Contracts.Features.Chat.MarkRead.MarkReadValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.GetConversation.GetConversationQuery>, Cozy.Contracts.Features.Chat.GetConversation.GetConversationValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.Safety.BlockUserCommand>, Cozy.Contracts.Features.Chat.Safety.BlockUserValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.Safety.ReportUserCommand>, Cozy.Contracts.Features.Chat.Safety.ReportUserValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Chat.GetReceipts.GetReceiptsQuery>, Cozy.Contracts.Features.Chat.GetReceipts.GetReceiptsValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Parties.CreateParty.CreatePartyCommand>, Cozy.Contracts.Features.Parties.CreateParty.CreatePartyValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Parties.ChangeParty.ChangePartyCommand>, Cozy.Contracts.Features.Parties.ChangeParty.ChangePartyValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Parties.Queries.GetPartyQuery>, Cozy.Contracts.Features.Parties.Queries.GetPartyValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Parties.Queries.ListPartiesQuery>, Cozy.Contracts.Features.Parties.Queries.ListPartiesValidator>();
    services.AddScoped<IValidator<Cozy.Contracts.Features.Parties.Queries.GetPartyMembersQuery>, Cozy.Contracts.Features.Parties.Queries.GetPartyMembersValidator>();
    // Recovery keeps administrator authorization before reason validation and its existing error envelope.
    services.AddScoped<Cozy.Contracts.Features.Chat.ReplaySocialWork.ReplaySocialWorkValidator>();

    return services;
  }
}
