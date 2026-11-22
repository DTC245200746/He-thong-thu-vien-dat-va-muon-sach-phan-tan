var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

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

app.Run();
