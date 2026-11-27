namespace Library.Api.Infrastructure.Entities;

public sealed class Reservation
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BookId { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public string? DecisionReason { get; set; }

    public LibraryUser User { get; set; } = null!;
    public Book Book { get; set; } = null!;
}
