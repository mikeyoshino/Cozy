namespace Cozy.Features.Marketplace.CreateListing;

using Cozy.Features.Ticketing;
using Cozy.Platform.Identity;

public sealed class CreateListingHandler(
  ITicketStore ticketStore,
  IListingStore listingStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreateListing.Command, Result<CreateListing.Response>>
{
  public async Task<Result<CreateListing.Response>> Handle(
    CreateListing.Command command,
    CancellationToken cancellationToken)
  {
    var ticket = await ticketStore.GetTicketAsync(new TicketId(command.TicketId), cancellationToken);

    if (ticket is null)
    {
      return ApiProblem.NotFound("ticket_not_found", "ไม่พบตั๋วที่ระบุ");
    }

    if (ticket.OwnerUserId != currentUser.UserId)
    {
      return ApiProblem.Forbidden("you can only resell your own ticket");
    }

    ticket.List();

    var listing = Listing.Create(ticket.Id.Value, currentUser.UserId, ticket.FaceValue, command.AskingPrice);

    listingStore.Add(listing);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateListing.Response(listing.Id.Value, listing.FaceValue, listing.AskingPrice);
  }
}
