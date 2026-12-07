namespace Library.Contracts;

public sealed record UserReservationSummaryResponse(
    Guid ReservationId,
    Guid BookId,
    string BookTitle,
    ReservationStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? DecisionReason);
