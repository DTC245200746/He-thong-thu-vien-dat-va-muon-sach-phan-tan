using Library.Api.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace Library.Api.Infrastructure.Data;

public sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public DbSet<Book> Books => Set<Book>();
    public DbSet<LibraryUser> Users => Set<LibraryUser>();
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Book>(entity =>
        {
            entity.ToTable("Books", table =>
            {
                table.HasCheckConstraint("CK_Books_TotalCopies_NonNegative", "\"TotalCopies\" >= 0");
                table.HasCheckConstraint("CK_Books_AvailableCopies_Range", "\"AvailableCopies\" >= 0 AND \"AvailableCopies\" <= \"TotalCopies\"");
            });
            entity.HasKey(book => book.Id);
            entity.Property(book => book.Title).HasMaxLength(200).IsRequired();
            entity.Property(book => book.Author).HasMaxLength(160).IsRequired();
            entity.Property(book => book.Isbn).HasMaxLength(20).IsRequired();
            entity.HasIndex(book => book.Isbn).IsUnique();
        });

        modelBuilder.Entity<LibraryUser>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(user => user.Id);
            entity.Property(user => user.FullName).HasMaxLength(160).IsRequired();
            entity.Property(user => user.Email).HasMaxLength(254).IsRequired();
            entity.HasIndex(user => user.Email).IsUnique();
        });

        modelBuilder.Entity<Reservation>(entity =>
        {
            entity.ToTable("Reservations");
            entity.HasKey(reservation => reservation.Id);
            entity.Property(reservation => reservation.Status).HasMaxLength(16).IsRequired();
            entity.Property(reservation => reservation.DecisionReason).HasMaxLength(500);
            entity.HasIndex(reservation => new { reservation.UserId, reservation.CreatedAtUtc });
            entity.HasIndex(reservation => reservation.Status);
            entity.HasOne(reservation => reservation.User)
                .WithMany(user => user.Reservations)
                .HasForeignKey(reservation => reservation.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(reservation => reservation.Book)
                .WithMany()
                .HasForeignKey(reservation => reservation.BookId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
