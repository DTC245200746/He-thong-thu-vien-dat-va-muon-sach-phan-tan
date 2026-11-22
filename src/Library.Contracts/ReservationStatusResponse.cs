namespace Library.Contracts;

public sealed record ReservationStatusResponse(
    Guid ReservationId,
    ReservationStatus Status,
    DateTimeOffset CreatedAtUtc,
    string? DecisionReason);
