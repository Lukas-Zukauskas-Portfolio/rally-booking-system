using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Rally.Domain;

namespace Rally.Data;

public sealed class ClubDb(DbContextOptions<ClubDb> options) : IdentityDbContext<Member>(options)
{
    public DbSet<Court> Courts => Set<Court>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Slot> Slots => Set<Slot>();
    public DbSet<Notice> Notices => Set<Notice>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Booking>().HasIndex(b => new { b.MemberId, b.Date });
        model.Entity<Booking>().HasIndex(b => b.Date);
        model.Entity<Booking>().HasIndex(b => b.CheckoutId).IsUnique();
        model.Entity<Booking>().HasMany(b => b.Slots).WithOne().HasForeignKey(s => s.BookingId);
        // The database rejects any attempt to sell the same half hour twice.
        model.Entity<Slot>().HasKey(s => new { s.CourtId, s.Date, s.Minute });
        model.Entity<Slot>().HasIndex(s => s.Date);
        model.Entity<Notice>().HasIndex(n => new { n.SentUtc, n.NextAttemptUtc });
    }
}
