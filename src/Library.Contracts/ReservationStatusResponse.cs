namespace Library.Contracts;

public sealed record ReservationStatusResponse(
    Guid ReservationId,
    ReservationStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? DecisionReason);
