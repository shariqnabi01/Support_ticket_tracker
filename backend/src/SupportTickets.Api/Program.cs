using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using SupportTickets.Api.Data;
using SupportTickets.Api.Domain;
using SupportTickets.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new WireEnumJsonConverter<TicketStatus>());
        options.JsonSerializerOptions.Converters.Add(new WireEnumJsonConverter<TicketPriority>());
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Support Ticket Tracker API",
        Version = "v1",
        Description = "Create, list, update and summarise support tickets."
    });

    options.MapType<TicketStatus>(() => EnumSchema("open", "in_progress", "closed"));
    options.MapType<TicketPriority>(() => EnumSchema("low", "medium", "high"));

    var xmlName = $"{typeof(Program).Assembly.GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlName);
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath);
});

var connectionString = builder.Configuration.GetConnectionString("Default");
var databaseProvider = builder.Configuration["Database:Provider"];
var useSqlite = string.Equals(databaseProvider, "Sqlite", StringComparison.OrdinalIgnoreCase);
if (useSqlite)
    connectionString = SqliteConnectionString(connectionString);

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (useSqlite)
        options.UseSqlite(connectionString);
    else
        options.UseSqlServer(connectionString);
});

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
    ?? ["http://localhost:5173"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("frontend", policy =>
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod());
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Support Ticket Tracker API");
    options.DocumentTitle = "Support Ticket Tracker API";
});

app.UseCors("frontend");

var indexFile = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "index.html");
if (File.Exists(indexFile))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
else
{
    app.MapGet("/", () => Results.Redirect("/swagger"));
}

app.MapControllers();

if (File.Exists(indexFile))
    app.MapFallbackToFile("index.html");

await ApplyMigrationsAsync(app);
app.Run();

static async Task ApplyMigrationsAsync(WebApplication app)
{
    if (app.Environment.IsEnvironment("Testing"))
        return;

    const int attempts = 15;
    for (var attempt = 1; attempt <= attempts; attempt++)
    {
        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (database.Database.IsSqlite())
            {
                await database.Database.EnsureCreatedAsync();
                app.Logger.LogInformation("SQLite database is ready.");
                return;
            }

            var apply = app.Configuration.GetValue("Database:ApplyMigrations", app.Environment.IsDevelopment());
            if (!apply || !database.Database.IsSqlServer())
                return;

            await database.Database.MigrateAsync();
            app.Logger.LogInformation("Database migrations applied.");
            return;
        }
        catch (Exception exception) when (attempt < attempts && exception is not ArgumentException)
        {
            app.Logger.LogWarning(
                exception,
                "Database not ready (attempt {Attempt} of {Attempts}). Retrying.",
                attempt,
                attempts);
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}

static string SqliteConnectionString(string? configured)
{
    const string fallback = "DataSource=/tmp/support-tickets.db";
    if (string.IsNullOrWhiteSpace(configured))
        return fallback;

    try
    {
        _ = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(configured);
        return configured;
    }
    catch (ArgumentException)
    {
        return fallback;
    }
}

static OpenApiSchema EnumSchema(params string[] values) => new()
{
    Type = JsonSchemaType.String,
    Enum = values.Select(value => (JsonNode)JsonValue.Create(value)!).ToList()
};

public partial class Program;
