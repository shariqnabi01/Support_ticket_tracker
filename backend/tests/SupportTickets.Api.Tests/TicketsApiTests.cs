using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportTickets.Api.Contracts;
using SupportTickets.Api.Data;
using SupportTickets.Api.Domain;
using SupportTickets.Api.Infrastructure;

namespace SupportTickets.Api.Tests;

public sealed class TicketsApiTests : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new WireEnumJsonConverter<TicketStatus>(),
            new WireEnumJsonConverter<TicketPriority>()
        }
    };

    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public TicketsApiTests(ApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Create_returns_created_ticket_and_location()
    {
        await ResetAsync();

        var response = await _client.PostAsJsonAsync("/api/tickets", new { title = "  Printer jam  ", priority = "high" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var created = await response.Content.ReadFromJsonAsync<TicketResponse>(Json);
        Assert.NotNull(created);
        Assert.Equal("Printer jam", created.Title);
        Assert.Null(created.Description);
        Assert.Equal(TicketStatus.Open, created.Status);
        Assert.Equal(TicketPriority.High, created.Priority);
        Assert.Equal(DateTimeKind.Utc, created.CreatedAt.Kind);

        var fetched = await _client.GetFromJsonAsync<TicketResponse>(response.Headers.Location, Json);
        Assert.Equal(created.Id, fetched!.Id);
    }

    [Fact]
    public async Task Create_with_blank_title_returns_400()
    {
        await ResetAsync();

        var response = await _client.PostAsJsonAsync("/api/tickets", new { title = "   " });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("Title is required.", body);
    }

    [Fact]
    public async Task Create_with_title_over_120_characters_returns_400()
    {
        await ResetAsync();

        var response = await _client.PostAsJsonAsync("/api/tickets", new { title = new string('a', 121) });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Title must be at most 120 characters.", body);
    }

    [Fact]
    public async Task Create_with_unknown_priority_returns_400()
    {
        await ResetAsync();

        var response = await _client.PostAsJsonAsync("/api/tickets", new { title = "Network down", priority = "urgent" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task List_filters_by_status_and_searches_title()
    {
        await ResetAsync();
        await CreateAsync("Printer jam", status: "open");
        await CreateAsync("Billing export failed", status: "in_progress");
        await CreateAsync("Closed printer queue", status: "closed");

        var filtered = await _client.GetFromJsonAsync<PagedResult<TicketResponse>>("/api/tickets?status=in_progress", Json);
        Assert.Equal(1, filtered!.TotalCount);
        Assert.Equal("Billing export failed", Assert.Single(filtered.Items).Title);

        var searched = await _client.GetFromJsonAsync<PagedResult<TicketResponse>>("/api/tickets?search=PRINTER", Json);
        Assert.Equal(2, searched!.TotalCount);
        Assert.All(searched.Items, ticket => Assert.Contains("printer", ticket.Title, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task List_rejects_unknown_status_and_paginates()
    {
        await ResetAsync();
        await CreateAsync("First");
        await CreateAsync("Second");
        await CreateAsync("Third");

        var invalid = await _client.GetAsync("/api/tickets?status=done");
        var invalidBody = await invalid.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("Status must be one of: open, in_progress, closed.", invalidBody);

        var page = await _client.GetFromJsonAsync<PagedResult<TicketResponse>>("/api/tickets?page=1&pageSize=2", Json);
        Assert.Equal(3, page!.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal(2, page.Items.Count);
        Assert.Equal("Third", page.Items[0].Title);
        Assert.Equal("Second", page.Items[1].Title);

        var lastPage = await _client.GetFromJsonAsync<PagedResult<TicketResponse>>("/api/tickets?page=2&pageSize=2", Json);
        Assert.Equal("First", Assert.Single(lastPage!.Items).Title);
    }

    [Fact]
    public async Task Update_changes_status_and_missing_ticket_returns_404()
    {
        await ResetAsync();
        var created = await CreateAsync("VPN dropouts", priority: "low");

        var updated = await _client.PutAsJsonAsync($"/api/tickets/{created.Id}", new
        {
            title = created.Title,
            description = "Happens after sleep",
            status = "in_progress",
            priority = "low"
        });

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var body = await updated.Content.ReadFromJsonAsync<TicketResponse>(Json);
        Assert.Equal(TicketStatus.InProgress, body!.Status);
        Assert.Equal("Happens after sleep", body.Description);

        var missing = await _client.GetAsync("/api/tickets/999999");
        var missingBody = await missing.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("Ticket not found", missingBody);
    }

    [Fact]
    public async Task Delete_removes_the_ticket()
    {
        await ResetAsync();
        var created = await CreateAsync("Duplicate alert");

        var deleted = await _client.DeleteAsync($"/api/tickets/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var missing = await _client.GetAsync($"/api/tickets/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var again = await _client.DeleteAsync($"/api/tickets/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    public async Task Summary_counts_each_status_and_priority_with_grouped_sql()
    {
        await ResetAsync();
        await CreateAsync("Open high", status: "open", priority: "high");
        await CreateAsync("Open medium", status: "open", priority: "medium");
        await CreateAsync("Working", status: "in_progress", priority: "low");
        await CreateAsync("Done", status: "closed", priority: "high");

        _factory.Sql.Commands.Clear();
        var summary = await _client.GetFromJsonAsync<TicketSummaryResponse>("/api/tickets/summary", Json);

        Assert.Equal(2, summary!.ByStatus.Open);
        Assert.Equal(1, summary.ByStatus.InProgress);
        Assert.Equal(1, summary.ByStatus.Closed);
        Assert.Equal(1, summary.ByPriority.Low);
        Assert.Equal(1, summary.ByPriority.Medium);
        Assert.Equal(2, summary.ByPriority.High);

        var aggregates = _factory.Sql.Commands
            .Where(sql => sql.Contains("Tickets", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(aggregates);
        Assert.All(aggregates, sql =>
        {
            Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("COUNT", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Title", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Description", sql, StringComparison.OrdinalIgnoreCase);
        });
    }

    private async Task ResetAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await database.Tickets.ExecuteDeleteAsync();
        _factory.Sql.Commands.Clear();
    }

    private async Task<TicketResponse> CreateAsync(string title, string? status = null, string? priority = null)
    {
        var payload = new Dictionary<string, string> { ["title"] = title };
        if (status is not null)
            payload["status"] = status;
        if (priority is not null)
            payload["priority"] = priority;

        var response = await _client.PostAsJsonAsync("/api/tickets", payload);
        response.EnsureSuccessStatusCode();
        var ticket = await response.Content.ReadFromJsonAsync<TicketResponse>(Json);
        return ticket ?? throw new InvalidOperationException("Create returned an empty body.");
    }
}
