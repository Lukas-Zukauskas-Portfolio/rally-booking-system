using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rally.Data;
using Rally.Domain;

namespace Rally.Features;

public static class Courts
{
    public static void MapCourts(this RouteGroupBuilder api)
    {
        api.MapGet("/courts", (ClubDb db) => db.Courts.AsNoTracking().OrderBy(c => c.Id).ToListAsync())
            .WithTags("Availability");
        api.MapGet("/suggestions", Suggest).WithTags("Availability");
        api.MapGet("/availability", Availability).WithTags("Availability");
    }

    private static async Task<IResult> Suggest(int duration, string sport, string period, int? budget,
        ClubDb db, TimeProvider clock)
    {
        if (!Club.Durations.Contains(duration) || !MatchFinder.Periods.Contains(period) || budget is <= 0)
            return Accounts.Bad("Check the duration, time of day and budget.");
        var courts = await db.Courts.AsNoTracking().Where(c => c.Sport == sport).ToListAsync();
        if (courts.Count == 0) return Accounts.Bad("Choose a valid sport.");

        var now = Club.Now(clock);
        var from = DateOnly.FromDateTime(now);
        var until = from.AddDays(MatchFinder.Days);
        var slots = await db.Slots.AsNoTracking().Where(s => s.Date >= from && s.Date < until).ToListAsync();
        var occupied = slots.Select(s => (s.CourtId, s.Date, s.Minute)).ToHashSet();
        return Results.Ok(MatchFinder.Find(now, courts, occupied, duration, period, budget).Take(4).ToList());
    }

    private static async Task<IResult> Availability(DateOnly date, int duration, string sport,
        Guid? moving, ClaimsPrincipal user, ClubDb db, TimeProvider clock)
    {
        var now = Club.Now(clock);
        if (!Club.InRange(date, now) || !Club.Durations.Contains(duration))
            return Accounts.Bad("Choose a valid day and session length.");
        var courts = await db.Courts.AsNoTracking().Where(c => c.Sport == sport).OrderBy(c => c.Id).ToListAsync();
        if (courts.Count == 0) return Accounts.Bad("Choose a valid sport.");

        var slots = db.Slots.AsNoTracking().Where(s => s.Date == date);
        if (moving != null)
        {
            if (user.Identity?.IsAuthenticated != true || !await db.Bookings.AnyAsync(
                b => b.Id == moving && b.MemberId == user.MemberId() && !b.IsBlock && b.CancelledUtc == null))
                return Results.NotFound();
            slots = slots.Where(s => s.BookingId != moving);
        }
        var occupied = (await slots.ToListAsync()).Select(s => (s.CourtId, s.Date, s.Minute)).ToHashSet();
        var starts = Club.Minutes(Club.Open, Club.Close - Club.Open)
            .Where(start => start + duration <= Club.Close && Club.Local(date, start) > now).ToArray();

        return Results.Ok(courts.Select(c => new
        {
            court = c, price = Club.Price(c.HourlyPrice, duration),
            times = starts.Select(start => new
            {
                start,
                available = MatchFinder.IsFree(occupied, c.Id, date, start, duration)
            })
        }));
    }
}
