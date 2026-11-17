namespace Cozy.Application.Marketplace.CreateListing;

using Cozy.Contracts.Marketplace.CreateListing;

public sealed class CreateListingHandler(IAppDbContext db, ICurrentUser currentUser)
  : IRequestHandler<CreateListingCommand, Result<CreateListingResponse>>
{
  public async Task<Result<CreateListingResponse>> Handle(
    CreateListingCommand command,
    CancellationToken cancellationToken)
  {
    var ticket = await db.Tickets
      .FirstOrDefaultAsync(ticket => ticket.Id == new TicketId(command.TicketId), cancellationToken);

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

    db.Listings.Add(listing);
    await db.SaveChangesAsync(cancellationToken);

    return new CreateListingResponse(listing.Id.Value, listing.FaceValue, listing.AskingPrice);
  }
}
