using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Rally.Data;
using Rally.Domain;

namespace Rally.Features;

public sealed class BookingService(ClubDb db, TimeProvider clock, ILogger<BookingService> log)
{
    public async Task<IResult> Reserve(Reservation input, ClaimsPrincipal user, bool block = false, Guid? moveId = null)
    {
        var error = Club.Validate(input, Club.Now(clock));
        if (error != null) return Accounts.Bad(error);
        var court = await db.Courts.FindAsync(input.CourtId);
        if (court == null) return Accounts.Bad("Choose a court.");

        // The move and the new claim share one transaction. A failed move restores the old slots.
        await using var transaction = await db.Database.BeginTransactionAsync();
        Booking booking;
        if (moveId.HasValue)
        {
            var current = await db.Bookings.Include(b => b.Member)
                .SingleOrDefaultAsync(b => b.Id == moveId && b.MemberId == user.MemberId() && !b.IsBlock);
            if (current is null) return Results.NotFound();
            if (current.CancelledUtc != null || Club.Local(current.Date, current.Start) <= Club.Now(clock))
                return Conflict("Only upcoming reservations can be moved.");
            if (input.CourtId != current.CourtId || input.Duration != current.Duration)
                return Accounts.Bad("A move must keep the same court and duration.");
            booking = current;
            await db.Slots.Where(s => s.BookingId == booking.Id).ExecuteDeleteAsync();
        }
        else
        {
            var member = await db.Users.FindAsync(user.MemberId());
            if (member is null) return Results.Unauthorized();
            booking = new Booking
            {
                MemberId = member.Id, Member = member, CourtId = court.Id, Court = court,
                Duration = input.Duration, IsBlock = block, CreatedUtc = clock.GetUtcNow().UtcDateTime,
                Amount = block ? 0 : Club.Price(court.HourlyPrice, input.Duration)
            };
            db.Bookings.Add(booking);
        }

        booking.Date = input.Date;
        booking.Start = input.Start;
        db.Slots.AddRange(Club.Claim(booking));
        if (!block) Notify(booking, moveId.HasValue ? "Booking moved" : "Booking confirmed");
        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: 1555 }
                                          && ex.Entries.Any(entry => entry.Entity is Slot))
        {
            return Conflict("This time was just taken. Choose another start time.");
        }

        log.LogInformation("Saved reservation {Id} on court {CourtId} for {Day} at {Minute}",
            booking.Id, court.Id, input.Date, input.Start);
        var view = BookingView.From(booking, Club.Now(clock));
        return moveId.HasValue ? Results.Ok(view) : Results.Created($"/api/bookings/{booking.Id}", view);
    }

    public async Task<IResult> Cancel(Guid id, ClaimsPrincipal user)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var booking = await db.Bookings.Include(b => b.Member).Include(b => b.Court)
            .SingleOrDefaultAsync(b => b.Id == id);
        if (booking is null || (booking.MemberId != user.MemberId() && !user.IsInRole(Seed.AdminRole)))
            return Results.NotFound();
        if (booking.CancelledUtc != null) return Results.NoContent();
        if (!booking.IsBlock && Club.Local(booking.Date, booking.Start) <= Club.Now(clock))
            return Conflict("This session has already started.");
        if (booking.CheckoutId != null && booking.Payment == Payment.Due)
            return Conflict("Finish or close the pending checkout before cancelling.");
        booking.CancelledUtc = clock.GetUtcNow().UtcDateTime;
        await db.Slots.Where(s => s.BookingId == id).ExecuteDeleteAsync();
        if (!booking.IsBlock) Notify(booking, "Booking cancelled");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        log.LogInformation("Cancelled reservation {Id}", id);
        return Results.NoContent();
    }

    public async Task<IResult> Settle(Guid id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var booking = await db.Bookings.Include(b => b.Member).Include(b => b.Court)
            .SingleOrDefaultAsync(b => b.Id == id && !b.IsBlock);
        if (booking == null) return Results.NotFound();
        if (booking.CancelledUtc != null && booking.Payment is Payment.AtDesk or Payment.Online)
        {
            booking.Payment = Payment.Refunded;
            Notify(booking, "Refund recorded");
        }
        else if (booking.CancelledUtc == null && booking.CheckoutId == null && booking.Payment == Payment.Due)
        {
            booking.Payment = Payment.AtDesk;
            Notify(booking, "Payment received");
        }
        else return Conflict("The payment status has changed. Refresh the schedule.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.NoContent();
    }

    // Save the email with the booking. The worker delivers only committed changes.
    public void Notify(Booking booking, string subject)
    {
        var view = BookingView.From(booking, Club.Now(clock));
        db.Notices.Add(new Notice
        {
            Recipient = booking.Member.Email!,
            Subject = $"{subject} · {view.Reference}",
            Body = $"""
                Hi {booking.Member.DisplayName},

                {subject} at Fjord Racquet Club.
                {booking.Court.Sport} · {booking.Court.Name}
                {booking.Date:yyyy-MM-dd} · {Club.Time(booking.Start)}–{Club.Time(booking.Start + booking.Duration)} (Oslo)
                {booking.Amount} NOK · {view.Payment}
                Reference {view.Reference}

                View your reservation in Rally under My bookings.
                """
        });
    }

    public static IResult Conflict(string detail) => Results.Problem(detail, statusCode: 409);
}
