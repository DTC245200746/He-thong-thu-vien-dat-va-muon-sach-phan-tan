namespace Library.Api.Infrastructure.Entities;

public sealed class LibraryUser
{
    public Guid Id { get; set; }
    public required string FullName { get; set; }
    public required string Email { get; set; }
    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
}
