using Library.Api.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Infrastructure.Data;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(LibraryDbContext db, CancellationToken cancellationToken = default)
    {
        if (!await db.Books.AnyAsync(cancellationToken))
        {
            db.Books.AddRange(
                new Book { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"), Title = "Clean Code", Author = "Robert C. Martin", Isbn = "9780132350884", TotalCopies = 3, AvailableCopies = 3, CreatedAtUtc = DateTimeOffset.UtcNow },
                new Book { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2"), Title = "Designing Data-Intensive Applications", Author = "Martin Kleppmann", Isbn = "9781449373320", TotalCopies = 2, AvailableCopies = 2, CreatedAtUtc = DateTimeOffset.UtcNow },
                new Book { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3"), Title = "The Pragmatic Programmer", Author = "David Thomas and Andrew Hunt", Isbn = "9780135957059", TotalCopies = 4, AvailableCopies = 4, CreatedAtUtc = DateTimeOffset.UtcNow },
                new Book { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4"), Title = "Introduction to Algorithms", Author = "Thomas H. Cormen et al.", Isbn = "9780262046305", TotalCopies = 2, AvailableCopies = 2, CreatedAtUtc = DateTimeOffset.UtcNow },
                new Book { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa5"), Title = "Domain-Driven Design", Author = "Eric Evans", Isbn = "9780321125217", TotalCopies = 1, AvailableCopies = 1, CreatedAtUtc = DateTimeOffset.UtcNow });
        }

        if (!await db.Users.AnyAsync(cancellationToken))
        {
            db.Users.Add(new LibraryUser
            {
                Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"),
                FullName = "Demo Reader",
                Email = "reader@example.test"
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
