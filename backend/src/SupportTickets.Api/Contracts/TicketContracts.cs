using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SupportTickets.Api;
using SupportTickets.Api.Domain;

namespace SupportTickets.Api.Contracts;

public sealed class TicketWriteRequest : IValidatableObject
{
    [Required(ErrorMessage = "Title is required.")]
    [MaxLength(TicketRules.MaxTitleLength, ErrorMessage = "Title must be at most 120 characters.")]
    public string Title { get; set; } = "";

    [MaxLength(TicketRules.MaxDescriptionLength, ErrorMessage = "Description must be at most 4000 characters.")]
    public string? Description { get; set; }

    public TicketStatus Status { get; set; } = TicketStatus.Open;

    public TicketPriority Priority { get; set; } = TicketPriority.Medium;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrEmpty(Title) && string.IsNullOrWhiteSpace(Title))
            yield return new ValidationResult("Title is required.", [nameof(Title)]);

        if (!Enum.IsDefined(Status))
            yield return new ValidationResult("Status must be one of: open, in_progress, closed.", [nameof(Status)]);

        if (!Enum.IsDefined(Priority))
            yield return new ValidationResult("Priority must be one of: low, medium, high.", [nameof(Priority)]);
    }
}

public sealed class TicketResponse
{
    public int Id { get; init; }

    public string Title { get; init; } = "";

    public string? Description { get; init; }

    public TicketStatus Status { get; init; }

    public TicketPriority Priority { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }

    public static TicketResponse From(Domain.Ticket ticket) => new()
    {
        Id = ticket.Id,
        Title = ticket.Title,
        Description = ticket.Description,
        Status = ticket.Status,
        Priority = ticket.Priority,
        CreatedAt = ticket.CreatedAt,
        UpdatedAt = ticket.UpdatedAt
    };
}

public sealed class PagedResult<T>
{
    public required IReadOnlyList<T> Items { get; init; }

    public required int Page { get; init; }

    public required int PageSize { get; init; }

    public required int TotalCount { get; init; }

    public required int TotalPages { get; init; }
}

public sealed class TicketSummaryResponse
{
    public StatusCounts ByStatus { get; init; } = new();

    public PriorityCounts ByPriority { get; init; } = new();
}

public sealed class StatusCounts
{
    [JsonPropertyName("open")]
    public int Open { get; init; }

    [JsonPropertyName("in_progress")]
    public int InProgress { get; init; }

    [JsonPropertyName("closed")]
    public int Closed { get; init; }
}

public sealed class PriorityCounts
{
    [JsonPropertyName("low")]
    public int Low { get; init; }

    [JsonPropertyName("medium")]
    public int Medium { get; init; }

    [JsonPropertyName("high")]
    public int High { get; init; }
}
