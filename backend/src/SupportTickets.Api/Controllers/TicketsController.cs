using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupportTickets.Api.Contracts;
using SupportTickets.Api.Data;
using SupportTickets.Api.Domain;
using SupportTickets.Api.Infrastructure;

namespace SupportTickets.Api.Controllers;

[ApiController]
[Route("api/tickets")]
public sealed class TicketsController(AppDbContext db, ILogger<TicketsController> logger) : ControllerBase
{
    /// <summary>Lists tickets. Filter by status, search the title, and page through the result.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<TicketResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<TicketResponse>>> List(
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = TicketRules.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        TicketStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!WireFormat.TryFromWire<TicketStatus>(status, out var parsed))
                ModelState.AddModelError(nameof(status), "Status must be one of: open, in_progress, closed.");
            else
                statusFilter = parsed;
        }

        if (page < 1)
            ModelState.AddModelError(nameof(page), "Page must be at least 1.");

        if (pageSize is < 1 or > TicketRules.MaxPageSize)
            ModelState.AddModelError(nameof(pageSize), $"Page size must be between 1 and {TicketRules.MaxPageSize}.");

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (term is { Length: > TicketRules.MaxTitleLength })
            ModelState.AddModelError(nameof(search), $"Search must be at most {TicketRules.MaxTitleLength} characters.");

        if (page >= 1 && pageSize is >= 1 and <= TicketRules.MaxPageSize)
        {
            try
            {
                _ = checked((page - 1) * pageSize);
            }
            catch (OverflowException)
            {
                ModelState.AddModelError(nameof(page), "Page is too large.");
            }
        }

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var query = db.Tickets.AsNoTracking();

        if (statusFilter is TicketStatus filter)
            query = query.Where(ticket => ticket.Status == filter);

        if (term is not null)
        {
            var lowered = term.ToLower();
            query = query.Where(ticket => ticket.Title.ToLower().Contains(lowered));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(ticket => ticket.CreatedAt)
            .ThenByDescending(ticket => ticket.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ticket => new TicketResponse
            {
                Id = ticket.Id,
                Title = ticket.Title,
                Description = ticket.Description,
                Status = ticket.Status,
                Priority = ticket.Priority,
                CreatedAt = ticket.CreatedAt,
                UpdatedAt = ticket.UpdatedAt
            })
            .ToListAsync(cancellationToken);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        return Ok(new PagedResult<TicketResponse>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = totalPages
        });
    }

    /// <summary>
    /// Counts tickets per status and per priority. Both counts are SQL GROUP BY aggregates,
    /// so the database does not return every ticket.
    /// </summary>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(TicketSummaryResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<TicketSummaryResponse>> Summary(CancellationToken cancellationToken)
    {
        var byStatus = await db.Tickets
            .GroupBy(ticket => ticket.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var byPriority = await db.Tickets
            .GroupBy(ticket => ticket.Priority)
            .Select(group => new { Priority = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var statusCounts = byStatus.ToDictionary(row => row.Status, row => row.Count);
        var priorityCounts = byPriority.ToDictionary(row => row.Priority, row => row.Count);

        return Ok(new TicketSummaryResponse
        {
            ByStatus = new StatusCounts
            {
                Open = statusCounts.GetValueOrDefault(TicketStatus.Open),
                InProgress = statusCounts.GetValueOrDefault(TicketStatus.InProgress),
                Closed = statusCounts.GetValueOrDefault(TicketStatus.Closed)
            },
            ByPriority = new PriorityCounts
            {
                Low = priorityCounts.GetValueOrDefault(TicketPriority.Low),
                Medium = priorityCounts.GetValueOrDefault(TicketPriority.Medium),
                High = priorityCounts.GetValueOrDefault(TicketPriority.High)
            }
        });
    }

    /// <summary>Returns one ticket.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(TicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketResponse>> Get(int id, CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new TicketResponse
            {
                Id = item.Id,
                Title = item.Title,
                Description = item.Description,
                Status = item.Status,
                Priority = item.Priority,
                CreatedAt = item.CreatedAt,
                UpdatedAt = item.UpdatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        return ticket is null ? TicketNotFound(id) : Ok(ticket);
    }

    /// <summary>Creates a ticket. Status defaults to open and priority defaults to medium.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(TicketResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TicketResponse>> Create(
        TicketWriteRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = new Ticket
        {
            Title = request.Title.Trim(),
            Description = NormalizeDescription(request.Description),
            Status = request.Status,
            Priority = request.Priority
        };

        db.Tickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Created ticket {TicketId}", ticket.Id);

        var response = TicketResponse.From(ticket);
        return CreatedAtAction(nameof(Get), new { id = ticket.Id }, response);
    }

    /// <summary>Replaces the title, description, status and priority of a ticket.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(TicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketResponse>> Update(
        int id,
        TicketWriteRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (ticket is null)
            return TicketNotFound(id);

        ticket.Title = request.Title.Trim();
        ticket.Description = NormalizeDescription(request.Description);
        ticket.Status = request.Status;
        ticket.Priority = request.Priority;

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Updated ticket {TicketId}", ticket.Id);
        return Ok(TicketResponse.From(ticket));
    }

    /// <summary>Deletes a ticket.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var deleted = await db.Tickets
            .Where(ticket => ticket.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        if (deleted == 0)
            return TicketNotFound(id);

        logger.LogInformation("Deleted ticket {TicketId}", id);
        return NoContent();
    }

    private ActionResult TicketNotFound(int id) => Problem(
        title: "Ticket not found",
        detail: $"No ticket exists with id {id}.",
        statusCode: StatusCodes.Status404NotFound);

    private static string? NormalizeDescription(string? description)
        => string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
