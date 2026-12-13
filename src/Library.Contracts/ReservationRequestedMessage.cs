namespace Library.Contracts;

/// <summary>
/// Message published when a reservation request is accepted for background processing.
/// </summary>
public sealed record ReservationRequestedMessage(
    Guid MessageId,
    Guid ReservationId,
    Guid UserId,
    Guid BookId,
    DateTimeOffset CreatedAtUtc,
    string? CorrelationId = null);
