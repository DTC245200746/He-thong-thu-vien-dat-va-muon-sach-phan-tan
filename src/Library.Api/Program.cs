using Library.Contracts;
using Library.Infrastructure.Data;
using Library.Infrastructure.Entities;
using Library.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

// Docker invokes the same application binary to probe the readiness endpoint.
if (args.Contains("--health-probe"))
{
    try
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        using var response = await client.GetAsync("http://127.0.0.1:8080/health/ready");
        Environment.ExitCode = response.IsSuccessStatusCode ? 0 : 1;
    }
    catch (HttpRequestException) { Environment.ExitCode = 1; }
    catch (TaskCanceledException) { Environment.ExitCode = 1; }
    return;
}

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("LibraryDb")
    ?? throw new InvalidOperationException("Connection string 'LibraryDb' is not configured.");

builder.Services.AddDbContext<LibraryDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddSingleton<ReservationMessagePublisher>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var app = builder.Build();

// Add a traceable correlation ID to every HTTP request and response.
app.Use(async (context, next) =>
{
    var requestedCorrelationId = context.Request.Headers["X-Correlation-ID"].ToString();
    var correlationId = Guid.TryParse(requestedCorrelationId, out var parsedCorrelationId)
        ? parsedCorrelationId.ToString("N")
        : Guid.NewGuid().ToString("N");

    context.TraceIdentifier = correlationId;
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Correlation-ID"] = correlationId;
        return Task.CompletedTask;
    });

    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
        .CreateLogger("Library.Api.Request");
    using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
    {
        await next();
    }
});

// Serve the browser client from wwwroot while keeping the JSON API on the same origin.
app.UseDefaultFiles();
app.UseStaticFiles();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
    await db.Database.MigrateAsync();
    await DatabaseSeeder.SeedAsync(db);
}

app.MapGet("/", () => Results.Ok(new
{
    message = "Library API is running.",
    healthUrl = "/health"
}));

app.MapGet("/health", () => Results.Ok(new
{
    status = "Healthy",
    service = "Library.Api",
    timestampUtc = DateTimeOffset.UtcNow
}));

app.MapGet("/health/ready", async (
    LibraryDbContext db, IOptions<RabbitMqOptions> options, CancellationToken cancellationToken) =>
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(3));
    var database = false;
    var rabbitmq = false;
    try { database = await db.Database.CanConnectAsync(timeout.Token); }
    catch (Exception) when (!cancellationToken.IsCancellationRequested) { }

    try
    {
        var settings = options.Value;
        var factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password,
            ClientProvidedName = "library-api:readiness"
        };
        await using var connection = await factory.CreateConnectionAsync(timeout.Token);
        rabbitmq = connection.IsOpen;
    }
    catch (Exception) when (!cancellationToken.IsCancellationRequested) { }

    return Results.Json(new { status = database && rabbitmq ? "Healthy" : "Unhealthy", database, rabbitmq },
        statusCode: database && rabbitmq ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});

app.MapGet("/books", async (LibraryDbContext db, CancellationToken cancellationToken) =>
{
    var books = await db.Books
        .AsNoTracking()
        .OrderBy(book => book.Title)
        .Select(book => new BookSummaryResponse(
            book.Id,
            book.Title,
            book.Author,
            book.Isbn,
            book.AvailableCopies))
        .ToListAsync(cancellationToken);

    return Results.Ok(books);
});

app.MapGet("/books/{id:guid}", async (Guid id, LibraryDbContext db, CancellationToken cancellationToken) =>
{
    var book = await db.Books
        .AsNoTracking()
        .Where(book => book.Id == id)
        .Select(book => new BookSummaryResponse(
            book.Id,
            book.Title,
            book.Author,
            book.Isbn,
            book.AvailableCopies))
        .SingleOrDefaultAsync(cancellationToken);

    return book is null
        ? Results.Problem(title: "Không tìm thấy sách.", statusCode: StatusCodes.Status404NotFound)
        : Results.Ok(book);
});

app.MapPost("/reservations", async (
    CreateReservationRequest request,
    LibraryDbContext db,
    ReservationMessagePublisher publisher,
    ILogger<Program> logger,
    HttpContext httpContext,
    CancellationToken cancellationToken) =>
{
    if (request.UserId == Guid.Empty || request.BookId == Guid.Empty)
    {
        return Results.Problem(
            title: "Dữ liệu đặt mượn không hợp lệ.",
            detail: "userId và bookId phải là UUID khác giá trị rỗng.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (!await db.Users.AnyAsync(user => user.Id == request.UserId, cancellationToken))
    {
        return Results.Problem(
            title: "Không tìm thấy người dùng.",
            statusCode: StatusCodes.Status404NotFound);
    }

    if (!await db.Books.AnyAsync(book => book.Id == request.BookId, cancellationToken))
    {
        return Results.Problem(
            title: "Không tìm thấy sách.",
            statusCode: StatusCodes.Status404NotFound);
    }

    var now = DateTimeOffset.UtcNow;
    var reservation = new Reservation
    {
        Id = Guid.NewGuid(),
        UserId = request.UserId,
        BookId = request.BookId,
        Status = ReservationStatus.Pending.ToString(),
        CreatedAtUtc = now,
        UpdatedAtUtc = now
    };

    db.Reservations.Add(reservation);
    await db.SaveChangesAsync(cancellationToken);

    var message = new ReservationRequestedMessage(
        Guid.NewGuid(),
        reservation.Id,
        reservation.UserId,
        reservation.BookId,
        now,
        httpContext.TraceIdentifier);

    try
    {
        // The reservation has been persisted, so finish publishing even if the client disconnects.
        await publisher.PublishAsync(message, CancellationToken.None);
    }
    catch (Exception exception)
    {
        reservation.Status = ReservationStatus.Rejected.ToString();
        reservation.UpdatedAtUtc = DateTimeOffset.UtcNow;
        reservation.DecisionReason = "Không thể gửi yêu cầu vào hàng đợi xử lý. Vui lòng thử lại.";
        await db.SaveChangesAsync(cancellationToken);
        logger.LogError(
            exception,
            "Could not publish reservation {ReservationId} with correlation {CorrelationId}",
            reservation.Id,
            httpContext.TraceIdentifier);

        return Results.Problem(
            title: "Dịch vụ đặt mượn hiện không khả dụng.",
            detail: "Yêu cầu chưa được đưa vào hàng đợi xử lý.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var response = new ReservationStatusResponse(
        reservation.Id,
        ReservationStatus.Pending,
        reservation.CreatedAtUtc,
        reservation.UpdatedAtUtc,
        reservation.DecisionReason);

    return Results.Accepted($"/reservations/{reservation.Id}", response);
});

app.MapGet("/reservations/{id:guid}", async (Guid id, LibraryDbContext db, CancellationToken cancellationToken) =>
{
    var reservation = await db.Reservations
        .AsNoTracking()
        .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    if (reservation is null)
    {
        return Results.Problem(
            title: "Không tìm thấy yêu cầu đặt mượn.",
            statusCode: StatusCodes.Status404NotFound);
    }

    return Results.Ok(new ReservationStatusResponse(
        reservation.Id,
        Enum.Parse<ReservationStatus>(reservation.Status),
        reservation.CreatedAtUtc,
        reservation.UpdatedAtUtc,
        reservation.DecisionReason));
});

app.MapGet("/users/{userId:guid}/reservations", async (
    Guid userId,
    LibraryDbContext db,
    CancellationToken cancellationToken) =>
{
    if (userId == Guid.Empty)
    {
        return Results.Problem(
            title: "Mã người dùng không hợp lệ.",
            detail: "userId phải là UUID khác giá trị rỗng.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (!await db.Users.AnyAsync(user => user.Id == userId, cancellationToken))
    {
        return Results.Problem(
            title: "Không tìm thấy người dùng.",
            statusCode: StatusCodes.Status404NotFound);
    }

    var reservations = await db.Reservations
        .AsNoTracking()
        .Where(reservation => reservation.UserId == userId)
        .OrderByDescending(reservation => reservation.CreatedAtUtc)
        .Select(reservation => new
        {
            reservation.Id,
            reservation.BookId,
            BookTitle = reservation.Book.Title,
            reservation.Status,
            reservation.CreatedAtUtc,
            reservation.UpdatedAtUtc,
            reservation.DecisionReason
        })
        .ToListAsync(cancellationToken);

    var response = reservations.Select(reservation => new UserReservationSummaryResponse(
        reservation.Id,
        reservation.BookId,
        reservation.BookTitle,
        Enum.Parse<ReservationStatus>(reservation.Status),
        reservation.CreatedAtUtc,
        reservation.UpdatedAtUtc,
        reservation.DecisionReason));

    return Results.Ok(response);
});

app.MapPost("/reservations/{id:guid}/borrow", async (
    Guid id,
    LibraryDbContext db,
    ILogger<Program> logger,
    HttpContext httpContext,
    CancellationToken cancellationToken) =>
{
    if (id == Guid.Empty)
    {
        return Results.Problem(
            title: "Mã yêu cầu không hợp lệ.",
            detail: "id phải là UUID khác giá trị rỗng.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var reservation = await db.Reservations
        .FromSqlInterpolated($"SELECT * FROM \"Reservations\" WHERE \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync(cancellationToken);

    if (reservation is null)
    {
        return Results.Problem(
            title: "Không tìm thấy yêu cầu đặt mượn.",
            statusCode: StatusCodes.Status404NotFound);
    }

    if (reservation.Status != ReservationStatus.Reserved.ToString())
    {
        return Results.Problem(
            title: "Không thể cho mượn yêu cầu này.",
            detail: $"Chỉ yêu cầu ở trạng thái Reserved mới được chuyển sang Borrowed. Trạng thái hiện tại: {reservation.Status}.",
            statusCode: StatusCodes.Status409Conflict);
    }

    var previousStatus = reservation.Status;
    reservation.Status = ReservationStatus.Borrowed.ToString();
    reservation.UpdatedAtUtc = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);

    logger.LogInformation(
        "Reservation {ReservationId} changed from {PreviousStatus} to {Status} with correlation {CorrelationId}",
        reservation.Id,
        previousStatus,
        reservation.Status,
        httpContext.TraceIdentifier);

    return Results.Ok(new ReservationStatusResponse(
        reservation.Id,
        ReservationStatus.Borrowed,
        reservation.CreatedAtUtc,
        reservation.UpdatedAtUtc,
        reservation.DecisionReason));
});

app.MapPost("/reservations/{id:guid}/return", async (
    Guid id,
    LibraryDbContext db,
    ILogger<Program> logger,
    HttpContext httpContext,
    CancellationToken cancellationToken) =>
{
    if (id == Guid.Empty)
    {
        return Results.Problem(
            title: "Mã yêu cầu không hợp lệ.",
            detail: "id phải là UUID khác giá trị rỗng.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var reservation = await db.Reservations
        .FromSqlInterpolated($"SELECT * FROM \"Reservations\" WHERE \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync(cancellationToken);

    if (reservation is null)
    {
        return Results.Problem(
            title: "Không tìm thấy yêu cầu đặt mượn.",
            statusCode: StatusCodes.Status404NotFound);
    }

    if (reservation.Status != ReservationStatus.Borrowed.ToString())
    {
        return Results.Problem(
            title: "Không thể trả yêu cầu này.",
            detail: $"Chỉ yêu cầu ở trạng thái Borrowed mới được chuyển sang Returned. Trạng thái hiện tại: {reservation.Status}.",
            statusCode: StatusCodes.Status409Conflict);
    }

    var copiesReturned = await db.Books
        .Where(book => book.Id == reservation.BookId && book.AvailableCopies < book.TotalCopies)
        .ExecuteUpdateAsync(
            setters => setters.SetProperty(book => book.AvailableCopies, book => book.AvailableCopies + 1),
            cancellationToken);

    if (copiesReturned != 1)
    {
        return Results.Problem(
            title: "Không thể cập nhật tồn kho khi trả sách.",
            detail: "Không tìm thấy sách hoặc số bản khả dụng đã bằng tổng số bản.",
            statusCode: StatusCodes.Status409Conflict);
    }

    var previousStatus = reservation.Status;
    reservation.Status = ReservationStatus.Returned.ToString();
    reservation.UpdatedAtUtc = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);

    logger.LogInformation(
        "Reservation {ReservationId} changed from {PreviousStatus} to {Status}; one copy returned for book {BookId} with correlation {CorrelationId}",
        reservation.Id,
        previousStatus,
        reservation.Status,
        reservation.BookId,
        httpContext.TraceIdentifier);

    return Results.Ok(new ReservationStatusResponse(
        reservation.Id,
        ReservationStatus.Returned,
        reservation.CreatedAtUtc,
        reservation.UpdatedAtUtc,
        reservation.DecisionReason));
});

app.Run();
