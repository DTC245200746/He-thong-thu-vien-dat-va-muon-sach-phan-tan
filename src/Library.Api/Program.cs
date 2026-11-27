using Library.Contracts;
using Library.Api.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("LibraryDb")
    ?? throw new InvalidOperationException("Connection string 'LibraryDb' is not configured.");

builder.Services.AddDbContext<LibraryDbContext>(options => options.UseNpgsql(connectionString));
var app = builder.Build();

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

app.Run();
