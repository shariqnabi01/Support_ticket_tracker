using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SupportTickets.Api;
using SupportTickets.Api.Domain;
using SupportTickets.Api.Infrastructure;

namespace SupportTickets.Api.Data;

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("Tickets");

        builder.HasKey(ticket => ticket.Id);

        builder.Property(ticket => ticket.Title)
            .HasMaxLength(TicketRules.MaxTitleLength)
            .IsRequired();

        builder.Property(ticket => ticket.Description)
            .HasMaxLength(TicketRules.MaxDescriptionLength);

        builder.Property(ticket => ticket.Status)
            .HasConversion(WireFormat.Converter<TicketStatus>())
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(ticket => ticket.Priority)
            .HasConversion(WireFormat.Converter<TicketPriority>())
            .HasMaxLength(20)
            .IsRequired();

        var utc = new UtcDateTimeConverter();
        builder.Property(ticket => ticket.CreatedAt)
            .HasConversion(utc)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.Property(ticket => ticket.UpdatedAt)
            .HasConversion(utc)
            .HasColumnType("datetime2")
            .IsRequired();

        builder.HasIndex(ticket => ticket.Status);
        builder.HasIndex(ticket => ticket.CreatedAt);
        builder.HasIndex(ticket => new { ticket.Status, ticket.CreatedAt });
    }
}
