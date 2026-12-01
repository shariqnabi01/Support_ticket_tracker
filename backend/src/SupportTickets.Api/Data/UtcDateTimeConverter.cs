using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SupportTickets.Api.Data;

/// <summary>
/// SQL Server datetime2 does not store a time zone. Values are UTC; mark them as such on read
/// so JSON serializes with a Z suffix and browsers do not treat them as local time.
/// </summary>
public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            value => value,
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
    {
    }
}
