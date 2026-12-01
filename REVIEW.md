# Code review

Reviewed as a pull request. Severity is about what happens if this ships, not about how easy the line is to tidy.

## Sample 1: `OrdersController`

### Critical

**1. The search query is built by concatenating `customer` into SQL.**

```csharp
"SELECT * FROM Orders WHERE CustomerName = '" + customer + "'"
```

`customer` is a query string. A value such as `'; DROP TABLE Orders; --` is sent to the server as part of the statement. `SqlClient` allows batches separated by `;`, and the connection logs in as `sa`, so the attacker is not limited to reading rows. They can read other tables, change data, or drop them. This is exploitable by anyone who can call the endpoint. Use a parameter, or LINQ through EF, which parameterizes for you.

**2. A production `sa` password is hardcoded.**

The connection string points at `prod-sql01` and logs in as `sa` with a password sitting in source. `sa` can do anything on that instance. The secret is now in git history, in any image built from this project, and in anyone's editor. It will also show up in a memory dump. Connection strings belong in configuration or a secret store, and the app should use a login that can only do what this endpoint needs. `sa` is the wrong login even after the password is moved.

**3. `Create` hides every failure and returns 200.**

```csharp
catch (Exception)
{
    return Ok();
}
```

A constraint failure, a dead connection, or a bug all look like a saved order to the caller. The order is gone, the client will not retry, and there is no log. That is silent data loss. Let the exception propagate to a handler that logs it and returns 500. Only catch an exception you can handle specifically.

### High

**4. A new `HttpClient` is created per order, and the call blocks on `.Result`.**

Each `HttpClient` owns sockets. Creating one per row and throwing it away exhausts the outbound port range under load. `.Result` blocks a thread-pool thread for the whole round trip. ASP.NET Core has no request sync context, so this is unlikely to deadlock the way it would on classic ASP.NET, but a burst of searches can still starve the thread pool. Exceptions come back wrapped in `AggregateException`. `decimal.Parse` is also culture-sensitive, so `"1.25"` from the tax API can throw or become `125` on a server whose culture uses a comma as the decimal mark. There is no timeout and no cancellation. One tax call per order is an N+1 against another service: a customer with 500 orders makes 500 sequential HTTP calls inside one request.

Create one `HttpClient` through `IHttpClientFactory`, use `await`, set a timeout, parse with `CultureInfo.InvariantCulture`, and do the tax lookups after the database read has finished and the connection is closed.

**5. The SQL connection, command, and reader are never disposed.**

If the tax call throws, none of them are disposed either. Those connections stay checked out of the pool until finalizers run. Under load the pool empties and later requests time out. `using` (or `await using`) on all three fixes it.

**6. `ShopDbContext` is constructed with `new` and never disposed.**

The field initializer bypasses dependency injection, so the context does not get the configured connection string, interceptors, or lifetime. A context is not thread-safe and it holds a connection. The controller creates one even for `Search`, which never uses it. Register the context with `AddDbContext` and inject it. The container disposes it at the end of the request.

### Medium

**7. `SELECT *` with no limit.**

The endpoint pulls every column, including any it does not map and any that get added later (notes, payment tokens, internal flags). A broad customer name returns the whole history in one response. Select the columns the response needs, and page the result.

**8. `Create` accepts the entity and returns an empty 200.**

There is no visible validation. If `Order` has fields the client should not set (id, paid flag, created date), the binder will set them. A success response should be `201 Created` with a location and the saved order. `[ApiController]` will turn data-annotation failures into 400, but this type shows no annotations, and the catch block still turns database failures into 200.

**9. The action is synchronous.**

`Open`, `ExecuteReader`, and `.Result` hold a worker thread for the whole database and HTTP wait. The rewritten action should be `async` and take a `CancellationToken`, so a client disconnect stops the work.

**10. The search result is a partial, in-memory object.**

Only `Id`, `Total`, and `Tax` are set. Callers cannot tell that the rest of `Order` is missing. Tax is computed and then discarded, because nothing saves it. Map a response DTO that contains exactly the fields you mean to return.

### Low

**11. The controller is doing three jobs.**

It builds SQL, calls another service, and shapes the HTTP response. That cannot be tested without a real database and a real tax API. A small query method and a tax client with an interface would let the controller stay a thin HTTP adapter.

**12. The tax URL is a magic string.**

Move the base address to configuration next to the typed client registration, so environments do not require a code change.

### Rewritten version

```csharp
[ApiController]
[Route("api/orders")]
public sealed class OrdersController(
    ShopDbContext db,
    IHttpClientFactory httpClientFactory,
    ILogger<OrdersController> logger) : ControllerBase
{
    [HttpGet("search")]
    public async Task<ActionResult<PagedResult<OrderSummary>>> Search(
        string customer,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customer) || customer.Length > 200)
        {
            ModelState.AddModelError(nameof(customer), "Customer name is required and must be at most 200 characters.");
        }

        if (page < 1)
            ModelState.AddModelError(nameof(page), "Page must be at least 1.");
        if (pageSize is < 1 or > 100)
            ModelState.AddModelError(nameof(pageSize), "Page size must be between 1 and 100.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var term = customer.Trim();
        var query = db.Orders.AsNoTracking().Where(order => order.CustomerName == term);
        var total = await query.CountAsync(cancellationToken);
        var orders = await query
            .OrderByDescending(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(order => new OrderSummary { Id = order.Id, Total = order.Total })
            .ToListAsync(cancellationToken);

        // The connection is released before any outbound HTTP call.
        var taxClient = httpClientFactory.CreateClient("tax");
        foreach (var order in orders)
        {
            using var response = await taxClient.GetAsync($"tax/{order.Id}", cancellationToken);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            order.Tax = decimal.Parse(body, CultureInfo.InvariantCulture);
        }

        return Ok(new PagedResult<OrderSummary>(orders, page, pageSize, total));
    }

    [HttpPost]
    public async Task<ActionResult<OrderSummary>> Create(
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var order = new Order
        {
            CustomerName = request.CustomerName.Trim(),
            Total = request.Total
        };

        db.Orders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Created order {OrderId}", order.Id);

        var summary = new OrderSummary { Id = order.Id, Total = order.Total };
        return CreatedAtAction(nameof(Search), new { customer = order.CustomerName }, summary);
    }
}
```

`CreateOrderRequest` carries only the fields a client is allowed to send, with `[Required]` and range checks. Registration looks like this:

```csharp
builder.Services.AddDbContext<ShopDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Shop")));

builder.Services.AddHttpClient("tax", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Tax:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(3);
});
```

The connection string comes from configuration or user secrets, never from source, and the login is not `sa`. Nothing catches `Exception` and pretends the write succeeded. EF parameterizes `CustomerName == term`, so the search can no longer change the statement.

## Sample 2: the 2025 orders report

The query is correct only in the happy path, and it cannot use an index on a 20 million row table. That is why the report page is slow.

### High

**1. `YEAR(o.OrderDate) = 2025` cannot seek an index.**

The predicate applies a function to the column. SQL Server will not seek an index on `OrderDate`; it scans the orders table and evaluates the year for every row. On 20 million rows that is the bulk of the cost, before the join or the sort. Write a range instead. A range is sargable: the optimizer can seek the index to the first order in 2025 and stop at the first order in 2026.

```sql
o.OrderDate >= '20250101'
AND o.OrderDate < '20260101'
```

The end is exclusive, so 31 December 2025 is included and 1 January 2026 is not. `YEAR()` also gets the calendar year of the stored value. Keep that assumption explicit: if `OrderDate` is UTC, this is the UTC year.

**2. `NOT IN (SELECT OrderId FROM Refunds)` is the wrong anti-join.**

If `Refunds.OrderId` contains a NULL, `NOT IN` is unknown for every row and the report returns nothing. That is a logic bug, not just a slow plan. `NOT IN` also tends to scan or spool the whole refund set. `NOT EXISTS` is NULL-safe, and with an index on `Refunds.OrderId` it is a nested-loop anti-join that stops at the first match.

**3. `LIKE '%' + @name + '%'` cannot seek an index on `Customers.Name`.**

A leading wildcard means every customer name is read. That is inherent in "contains". A normal B-tree index does not fix it. If the business can accept "starts with", `LIKE @name + '%'` can seek. If it really is "contains", use a full-text index and `CONTAINS`. Also pass `@name` as `nvarchar` if `Name` is `nvarchar`. A varchar parameter can force an implicit conversion of the column and make a seek impossible even for a prefix search.

### Medium

**4. `SELECT *` returns every column of both tables.**

The report page almost certainly needs a handful of columns. Wide rows cost more to read, more to sort, and they break the page when someone adds a column. List the columns. The sort can then be covered by an index instead of looking up the rest of the row.

**5. The comma join is an inner join written in the old style.**

`FROM Orders o, Customers c WHERE o.CustomerId = c.Id` is an inner join. The next person who edits the `WHERE` clause can drop the key predicate and turn it into a cross join of 20 million orders. Write `INNER JOIN`. The inner join is right if every order has a customer enforced by a foreign key. Orders with a missing customer disappear; that is worth confirming with the report owner.

**6. The indexes this query needs are not implied by the text.**

Without them the new predicate still sorts and joins by scanning. See the index list below.

**7. `ORDER BY o.OrderDate DESC` can spill.**

If the access path is not already ordered by `OrderDate`, SQL Server sorts the filtered rows and may spill that sort to tempdb. An index on `OrderDate` that covers the selected columns removes the sort.

**8. A report page that returns every matching 2025 order will time out even after the rewrite.**

A year of orders can still be millions of rows. The page should page (`OFFSET/FETCH`, or keyset pagination on `OrderDate, Id`) or the request will keep allocating memory until it fails.

### Low

**9. The plan can be sniffed for one value of `@name` and reused for another.**

This is secondary. The leading wildcard dominates. After the range rewrite, if the plan is unstable, compare it with `OPTION (RECOMPILE)` on a report that runs a few times a day. Do not start there.

**10. The report runs under the database's normal isolation level.**

Under locking read committed it can block, or be blocked by, writers on `Orders`. A report this size is a good reason to confirm that read committed snapshot is on, so the report reads a version instead of taking shared locks across the scan.

### Rewritten query

```sql
SELECT
    o.Id,
    o.OrderDate,
    o.CustomerId,
    c.Name AS CustomerName,
    o.Total
FROM Orders AS o
INNER JOIN Customers AS c
    ON c.Id = o.CustomerId
WHERE o.OrderDate >= '20250101'
  AND o.OrderDate < '20260101'
  AND c.Name LIKE N'%' + @name + N'%'
  AND NOT EXISTS (
      SELECT 1
      FROM Refunds AS r
      WHERE r.OrderId = o.Id
  )
ORDER BY o.OrderDate DESC, o.Id DESC
OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;
```

`@name` should be `nvarchar`. The paging parameters are there because this powers a page, not an export. Drop the `OFFSET` clause only if a caller really needs the full year, and then stream it rather than buffering it in the web process.

If the name filter can be full-text, replace the `LIKE` line with `AND CONTAINS(c.Name, @nameSearch)` and build `@nameSearch` in the application, with full-text operators escaped. Do not concatenate user text into a `CONTAINS` string any more than you would concatenate it into SQL.

### Indexes I would add

```sql
-- Seek the 2025 range and cover the columns the page selects.
-- DESC matches ORDER BY so the engine does not sort.
CREATE INDEX IX_Orders_OrderDate
    ON Orders (OrderDate DESC, Id DESC)
    INCLUDE (CustomerId, Total);

-- The anti-join seeks this per order. Filter out NULLs if OrderId is nullable.
CREATE INDEX IX_Refunds_OrderId
    ON Refunds (OrderId)
    WHERE OrderId IS NOT NULL;

-- Supports a prefix search (LIKE @name + '%'). It does not help LIKE '%term%'.
CREATE INDEX IX_Customers_Name
    ON Customers (Name);

-- Substring search. Requires a full-text catalog.
CREATE FULLTEXT INDEX ON Customers (Name)
    KEY INDEX PK_Customers;
```

`IX_Orders_CustomerId` should also exist if it is not already the foreign-key index. It is not the access path for this report once the date range is sargable and the name filter is a leading wildcard, but the join still needs it when the optimizer starts from a selective customer.

I would not add a filtered index for "the year 2025". The predicate changes every January, so the index would have to be rebuilt on a schedule. The range plus `IX_Orders_OrderDate` stays valid.

Check the plan after the change. The useful shape is a seek on `IX_Orders_OrderDate` for the year, a nested loop to `Customers`, and an anti-join seek on `IX_Refunds_OrderId`. A scan of `Orders` or a sort spill means the index is not covering the selected columns, or the predicate is still wrapped in a function.
