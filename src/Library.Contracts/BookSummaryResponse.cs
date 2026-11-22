namespace Library.Contracts;

public sealed record BookSummaryResponse(
    Guid Id,
    string Title,
    string Author,
    string Isbn,
    int AvailableCopies);
