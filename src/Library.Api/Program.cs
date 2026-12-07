using Library.Contracts;
using Library.Infrastructure.Data;
using Library.Infrastructure.Entities;
using Library.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("LibraryDb")
    ?? throw new InvalidOperationException("Connection string 'LibraryDb' is not configured.");

builder.Services.AddDbContext<LibraryDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddSingleton<ReservationMessagePublisher>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var app = builder.Build();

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

    return book is null ? Results.NotFound() : Results.Ok(book);
});

app.MapPost("/reservations", async (
    CreateReservationRequest request,
    LibraryDbContext db,
    ReservationMessagePublisher publisher,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (request.UserId == Guid.Empty || request.BookId == Guid.Empty)
    {
        return Results.BadRequest(new { message = "userId và bookId phải là UUID hợp lệ." });
    }

    if (!await db.Users.AnyAsync(user => user.Id == request.UserId, cancellationToken))
    {
        return Results.NotFound(new { message = "Không tìm thấy người dùng." });
    }

    if (!await db.Books.AnyAsync(book => book.Id == request.BookId, cancellationToken))
    {
        return Results.NotFound(new { message = "Không tìm thấy sách." });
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
        now);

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
        logger.LogError(exception, "Could not publish reservation {ReservationId}", reservation.Id);

        return Results.Problem(
            title: "Dịch vụ đặt mượn hiện không khả dụng.",
            detail: "Yêu cầu chưa được đưa vào hàng đợi xử lý.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var response = new ReservationStatusResponse(
        reservation.Id,
        ReservationStatus.Pending,
        reservation.CreatedAtUtc,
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
        return Results.NotFound();
    }

    return Results.Ok(new ReservationStatusResponse(
        reservation.Id,
        Enum.Parse<ReservationStatus>(reservation.Status),
        reservation.CreatedAtUtc,
        reservation.DecisionReason));
});

app.MapGet("/users/{userId:guid}/reservations", async (
    Guid userId,
    LibraryDbContext db,
    CancellationToken cancellationToken) =>
{
    if (!await db.Users.AnyAsync(user => user.Id == userId, cancellationToken))
    {
        return Results.NotFound(new { message = "Không tìm thấy người dùng." });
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

app.Run();
