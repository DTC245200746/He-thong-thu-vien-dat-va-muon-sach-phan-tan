namespace Library.Contracts;

public sealed record CreateReservationRequest(Guid UserId, Guid BookId);
