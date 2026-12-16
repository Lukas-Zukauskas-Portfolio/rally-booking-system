using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Rally.Data;
using Rally.Domain;

namespace Rally.Features;

public record BookingView(Guid Id, string Reference, string Court, int CourtId, string Sport,
    DateOnly Date, int Start, int Duration, int Amount, string Status, string Payment, bool Block)
{
    public static BookingView From(Booking b, DateTime now)
    {
        var start = Club.Local(b.Date, b.Start);
        var status = b.CancelledUtc != null ? "Cancelled" :
            start.AddMinutes(b.Duration) <= now ? "Completed" : start <= now ? "In play" : "Upcoming";
        var payment = b.IsBlock ? "Maintenance" : b.Payment switch
        {
            Domain.Payment.Refunded => "Refunded",
            Domain.Payment.Due when b.CancelledUtc != null => "Voided",
            Domain.Payment.Due when b.CheckoutId != null => "Checkout open",
            Domain.Payment.Due => "Pay at club",
            _ when b.CancelledUtc != null => "Refund due",
            Domain.Payment.Online => "Paid online",
            _ => "Paid at club"
        };
        return new(b.Id, b.Id.ToString("N")[..8].ToUpperInvariant(), b.Court.Name, b.CourtId,
            b.Court.Sport, b.Date, b.Start, b.Duration, b.Amount, status, payment, b.IsBlock);
    }
}

public static class Reservations
{
    public static void MapReservations(this RouteGroupBuilder api)
    {
        var bookings = api.MapGroup("/bookings").WithTags("Bookings").RequireAuthorization();
        bookings.MapPost("/", (Reservation input, ClaimsPrincipal user, BookingService service) =>
            service.Reserve(input, user));
        bookings.MapPut("/{id:guid}", (Guid id, Reservation input, ClaimsPrincipal user, BookingService service) =>
            service.Reserve(input, user, moveId: id));
        bookings.MapDelete("/{id:guid}", (Guid id, ClaimsPrincipal user, BookingService service) =>
            service.Cancel(id, user));

        bookings.MapGet("/", async (ClaimsPrincipal user, ClubDb db, TimeProvider clock) =>
        {
            var mine = await db.Bookings.AsNoTracking().Include(b => b.Court)
                .Where(b => b.MemberId == user.MemberId() && !b.IsBlock)
                .OrderBy(b => b.Date).ThenBy(b => b.Start).ToListAsync();
            return mine.Select(b => BookingView.From(b, Club.Now(clock)));
        });
        bookings.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ClubDb db, TimeProvider clock) =>
        {
            var item = await db.Bookings.AsNoTracking().Include(b => b.Court)
                .SingleOrDefaultAsync(b => b.Id == id && b.MemberId == user.MemberId());
            return item is null ? Results.NotFound() : Results.Ok(BookingView.From(item, Club.Now(clock)));
        });
        bookings.MapGet("/{id:guid}/calendar", Calendar);

        var admin = api.MapGroup("/admin").WithTags("Club management")
            .RequireAuthorization(policy => policy.RequireRole(Seed.AdminRole));
        admin.MapPost("/blocks", (Reservation input, ClaimsPrincipal user, BookingService service) =>
            service.Reserve(input, user, block: true));
        admin.MapPost("/settle/{id:guid}", (Guid id, BookingService service) => service.Settle(id));
        admin.MapGet("/day", DailyReport);
    }

    private static async Task<IResult> DailyReport(DateOnly date, ClubDb db, TimeProvider clock)
    {
        var all = await db.Bookings.AsNoTracking().Include(b => b.Court).Include(b => b.Member)
            .Where(b => b.Date == date).OrderBy(b => b.Start).ThenBy(b => b.CourtId).ToListAsync();
        var active = all.Where(b => b.CancelledUtc == null && !b.IsBlock).ToList();
        var blocked = all.Where(b => b.CancelledUtc == null && b.IsBlock).Sum(b => b.Duration);
        var capacity = await db.Courts.CountAsync() * (Club.Close - Club.Open) - blocked;
        return Results.Ok(new
        {
            count = active.Count,
            utilization = capacity == 0 ? 0 : (int)Math.Round(100d * active.Sum(b => b.Duration) / capacity),
            value = active.Sum(b => b.Amount),
            paid = active.Where(b => b.Payment != Payment.Due).Sum(b => b.Amount),
            rows = all.Select(b => new { booking = BookingView.From(b, Club.Now(clock)), name = b.Member.DisplayName })
        });
    }

    private static async Task<IResult> Calendar(Guid id, ClaimsPrincipal user, ClubDb db, TimeProvider clock)
    {
        var b = await db.Bookings.AsNoTracking().Include(b => b.Court)
            .SingleOrDefaultAsync(b => b.Id == id && b.MemberId == user.MemberId() && b.CancelledUtc == null);
        if (b is null) return Results.NotFound();
        var start = Club.Utc(b.Date, b.Start);
        var lines = new[]
        {
            "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Rally//Court Booking//EN", "BEGIN:VEVENT",
            $"UID:{b.Id}@rally.example", $"DTSTAMP:{clock.GetUtcNow():yyyyMMddTHHmmssZ}",
            $"DTSTART:{start:yyyyMMddTHHmmssZ}", $"DTEND:{start.AddMinutes(b.Duration):yyyyMMddTHHmmssZ}",
            $"SUMMARY:{b.Court.Sport} - {b.Court.Name}", "LOCATION:Fjord Racquet Club - Oslo",
            "END:VEVENT", "END:VCALENDAR", ""
        };
        return Results.File(Encoding.UTF8.GetBytes(string.Join("\r\n", lines)), "text/calendar", "rally.ics");
    }
}
