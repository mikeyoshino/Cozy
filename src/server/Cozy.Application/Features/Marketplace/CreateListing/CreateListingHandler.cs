namespace Cozy.Application.Features.Marketplace.CreateListing;

using Cozy.Contracts.Features.Marketplace.CreateListing;

public sealed class CreateListingHandler(
  IRepository<Ticket> tickets,
  IRepository<Listing> listings,
  IUnitOfWork unitOfWork,
  ICurrentUser currentUser)
  : IRequestHandler<CreateListingCommand, Result<CreateListingResponse>>
{
  public async Task<Result<CreateListingResponse>> Handle(
    CreateListingCommand command,
    CancellationToken cancellationToken)
  {
    var ticket = await tickets.FindAsync(
      ticket => ticket.Id == new TicketId(command.TicketId),
      cancellationToken);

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

    listings.Add(listing);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateListingResponse(listing.Id.Value, listing.FaceValue, listing.AskingPrice);
  }
}
