# Support desk

A small ticket tracker for a support queue. Agents can create a ticket, search and filter the list, change status, delete a ticket, and see how the queue splits by status and priority.

Live site: https://support-ticket-tracker-1.onrender.com/

Part 2 of the assessment is in [REVIEW.md](REVIEW.md). The optional LLM note is in [BONUS.md](BONUS.md).

## Stack

| Piece | Choice | Why |
| --- | --- | --- |
| API | ASP.NET Core on .NET 10 | The brief asks for ASP.NET Core on .NET 8 or later. .NET 10 is the SDK installed here, and the EF Core and test packages match it. |
| Data | EF Core 10 with SQL Server | Migrations live in source. Queries stay parameterized. The summary is two `GROUP BY` queries, not a load of every ticket. |
| Tests | xUnit and `WebApplicationFactory` | The tests hit the real HTTP pipeline, including validation and the SQL the summary endpoint generates. They run on SQLite so CI does not need SQL Server. |
| API docs | Swashbuckle | Swagger UI is the fastest way to try the endpoints. |
| UI | React 19, TypeScript, Vite | Typed response models, no `any`. The validation rules are plain functions with a Vitest check. |

There is no repository class. The controller talks to the `DbContext` directly because each query is short, and a wrapper would only forward the call. The HTTP tests cover the behavior.

## Run it

You need the .NET 10 SDK, Node 22 or later, and Docker.

The API listens on `http://localhost:5080`. The UI dev server listens on `http://localhost:5173` and proxies `/api` to the API. Swagger is at `http://localhost:5080/swagger`.

### Database

From `backend`, `docker compose up db` starts SQL Server 2025 and publishes port 1433. The development login is `sa` / `Dev_password123!`. That password is for this local container only. It is not a production secret, and a real deployment should inject `ConnectionStrings__Default` from a secret store instead of using `sa`.

On Apple Silicon, Docker on this machine emulates amd64 with a hypervisor that crashes the official SQL Server image (`qemu: uncaught target signal 11`). Use the ARM override, which runs Azure SQL Edge. It speaks the same protocol, and the EF Core SQL Server provider and the migrations are unchanged:

```bash
cd backend
docker compose -f docker-compose.yml -f docker-compose.arm.yml up db
```

Wait until the container is healthy (`docker compose ps`). The first start can take a minute.

### API

```bash
dotnet run --project backend/src/SupportTickets.Api
```

In Development the API applies migrations on startup and retries while SQL Server is still starting. EF command text is logged, so the summary `GROUP BY` is visible in the console.

### UI

```bash
cd frontend
npm install
npm run dev
```

Open `http://localhost:5173`.

### Everything in containers

```bash
cd backend
docker compose up --build
```

The UI is then at `http://localhost:8080` and the API at `http://localhost:5080`. On Apple Silicon add `-f docker-compose.arm.yml` before `up`.

A host that runs `docker build` from the repository root uses the root `Dockerfile`. That image serves the ticket desk at `/` and the API beside it. Swagger stays at `/swagger`. Render has no SQL Server, so this image stores tickets in a SQLite file at `/tmp/support-tickets.db`. That file is cleared when the instance restarts. To use SQL Server instead, set `Database__Provider` to `SqlServer`, `ConnectionStrings__Default` to the server connection string, and `Database__ApplyMigrations` to `true`. The process listens on `PORT` when that variable is set, and on 8080 otherwise. Compose still uses SQL Server and builds the UI from `frontend/Dockerfile`.

## Tests

```bash
dotnet test backend/SupportTickets.slnx
cd frontend && npm test
```

The API suite covers create, blank and over-long titles, an unknown priority, status filtering, case-insensitive title search, pagination, update, missing tickets, delete, and the summary counts. The summary test also asserts that the SQL sent for that request is a `GROUP BY` with `COUNT`, and that it does not select `Title` or `Description`.

GitHub Actions runs the same two suites on push and pull request. It does not start SQL Server, because the API tests do not need it.

## API

| Method | Path | What it does |
| --- | --- | --- |
| `GET` | `/api/tickets?status=&search=&page=&pageSize=` | Newest first. Filter by status, search the title, page the result. |
| `GET` | `/api/tickets/summary` | Counts per status and per priority. |
| `GET` | `/api/tickets/{id}` | One ticket, or 404. |
| `POST` | `/api/tickets` | Create. Returns 201 and a `Location` header. |
| `PUT` | `/api/tickets/{id}` | Replace title, description, status and priority. |
| `DELETE` | `/api/tickets/{id}` | Delete. Returns 204, or 404 if it is already gone. |

Bad input returns 400 with a ProblemDetails body (`application/problem+json`). A missing ticket returns 404 with the same shape. Status values are `open`, `in_progress` and `closed`. Priority values are `low`, `medium` and `high`.

`GET /api/tickets/summary` runs:

```csharp
db.Tickets.GroupBy(ticket => ticket.Status).Select(group => new { group.Key, Count = group.Count() })
db.Tickets.GroupBy(ticket => ticket.Priority).Select(group => new { group.Key, Count = group.Count() })
```

EF translates each of those to SQL. Statuses or priorities with no tickets are filled in as zero after those aggregates come back. That is at most six numbers, not the ticket rows.

## Assumptions

- JSON property names are camelCase. The status and priority *values* use the snake_case spellings from the brief.
- `PUT` replaces the writable fields. It does not change `id` or `createdAt`. Sending a partial body resets omitted status and priority to the defaults (`open`, `medium`), so the client sends the whole ticket.
- Description is optional, at most 4000 characters, and stored as null when it is blank.
- Title search is a case-insensitive substring. The translation uses `LOWER`, which is correct and will not seek a normal index. A full-text index is the next step if the table grows.
- Timestamps are UTC.
- Delete is a hard delete.
- Page size defaults to 20 and cannot exceed 100.
- There is no login. The brief lists it as optional, and a half-finished auth flow would be worse than a clear note. I would add it before exposing the API beyond a trusted network.
- Swagger is on in every environment so the API is easy to explore. A production host should turn it off or put it behind auth.
- The live site is https://support-ticket-tracker-1.onrender.com/ on Render. That host has no SQL Server, so the image stores tickets in a SQLite file that is cleared when the instance restarts. Docker Compose still uses SQL Server. There is no Azure deployment.

## With more time

- Sign-in, and allow edits only for signed-in agents. Reads could stay open for a shared wallboard.
- A `rowversion` column so two agents cannot overwrite each other's status change.
- An audit trail of status changes, instead of only the latest `updatedAt`.
- Full-text search on the title, and a CI job that runs the same tests against SQL Server with Testcontainers.
- The suggestion flow in [BONUS.md](BONUS.md), stored next to the ticket so the model cannot overwrite the agent's priority.
- Rate limiting, and health checks for the database.

## Layout

```
backend/src/SupportTickets.Api         ASP.NET Core API, EF Core model, migrations
backend/tests/SupportTickets.Api.Tests xUnit tests
frontend                                React UI
Dockerfile                     API image for a repository-root Docker build
backend/docker-compose.yml             SQL Server 2025, API, and the built UI
REVIEW.md                      Part 2
BONUS.md                       Optional LLM note
```
