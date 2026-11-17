namespace Cozy.Application.Marketplace.CreateListing;

using Cozy.Application.Abstractions;

public sealed class CreateListingHandler(
  ITicketRepository ticketRepository,
  IListingRepository listingRepository,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreateListingCommand, Result<CreateListingResponse>>
{
  public async Task<Result<CreateListingResponse>> Handle(
    CreateListingCommand command,
    CancellationToken cancellationToken)
  {
    var ticket = await ticketRepository.GetTicketAsync(new TicketId(command.TicketId), cancellationToken);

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

    listingRepository.Add(listing);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateListingResponse(listing.Id.Value, listing.FaceValue, listing.AskingPrice);
  }
}
