namespace Cozy.Features.Marketplace.CreateListing;

using Cozy.Features.Ticketing;
using Cozy.Platform.Identity;

public sealed class CreateListingHandler(
  ITicketStore ticketStore,
  IListingStore listingStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreateListingRequest, Result<CreateListingResponse>>
{
  public async Task<Result<CreateListingResponse>> Handle(
    CreateListingRequest command,
    CancellationToken cancellationToken)
  {
    var ticket = await ticketStore.GetTicketAsync(new TicketId(command.TicketId), cancellationToken);

    if (ticket is null)
    {
      return ApiError.From(TicketingErrorCode.TicketNotFound);
    }

    if (ticket.OwnerUserId != currentUser.UserId)
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    ticket.List();

    var listing = Listing.Create(ticket.Id.Value, currentUser.UserId, ticket.FaceValue, command.AskingPrice);

    listingStore.Add(listing);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateListingResponse(listing.Id.Value, listing.FaceValue, listing.AskingPrice);
  }
}
