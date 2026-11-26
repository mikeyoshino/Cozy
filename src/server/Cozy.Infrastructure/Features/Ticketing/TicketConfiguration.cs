namespace Cozy.Infrastructure.Features.Ticketing;

public sealed class TicketTypeConfiguration : IEntityTypeConfiguration<TicketType>
{
  public void Configure(EntityTypeBuilder<TicketType> builder)
  {
    builder.HasKey(ticketType => ticketType.Id);
    builder.Property(ticketType => ticketType.Id).HasConversion(id => id.Value, value => new TicketTypeId(value));
    builder.Property(ticketType => ticketType.Name).HasMaxLength(120).IsRequired();
    builder.Property(ticketType => ticketType.Price).HasPrecision(12, 2);
    builder.Ignore(ticketType => ticketType.Remaining);
    builder.Property(ticketType => ticketType.Sold).IsConcurrencyToken();
    builder.Property(ticketType => ticketType.BookingVersion).IsConcurrencyToken();
    builder.HasIndex(ticketType => ticketType.GigId);
  }
}

public sealed class TicketOrderConfiguration : IEntityTypeConfiguration<TicketOrder>
{
  public void Configure(EntityTypeBuilder<TicketOrder> builder)
  {
    builder.HasKey(order => order.Id);
    builder.Property(order => order.Id).HasConversion(id => id.Value, value => new TicketOrderId(value));
    builder.Property(order => order.UnitPrice).HasPrecision(12, 2);
    builder.Ignore(order => order.Total);
    builder.HasIndex(order => order.BuyerUserId);
    builder.HasIndex(order => new { order.BuyerUserId, order.RequestKey }).IsUnique().HasFilter("request_key IS NOT NULL");
  }
}

public sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
  public void Configure(EntityTypeBuilder<Ticket> builder)
  {
    builder.HasKey(ticket => ticket.Id);
    builder.Property(ticket => ticket.Id).HasConversion(id => id.Value, value => new TicketId(value));
    builder.Property(ticket => ticket.Code).HasMaxLength(32).IsRequired();
    builder.Property(ticket => ticket.FaceValue).HasPrecision(12, 2);
    builder.Property(ticket => ticket.Status).IsConcurrencyToken();
    builder.Property(ticket => ticket.OwnerUserId).IsConcurrencyToken();
    builder.HasIndex(ticket => ticket.Code).IsUnique();
    builder.HasIndex(ticket => ticket.OwnerUserId);
  }
}
