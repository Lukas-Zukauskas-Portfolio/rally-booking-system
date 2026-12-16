using Microsoft.AspNetCore.Identity;

namespace Rally.Domain;

public sealed class Member : IdentityUser
{
    public string DisplayName { get; set; } = "";
}

public sealed class Court
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Sport { get; set; }
    public required string Surface { get; set; }
    public int HourlyPrice { get; set; } // Whole NOK, always even
}

public enum Payment { Due, AtDesk, Online, Refunded }

public sealed class Booking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;
    public DateOnly Date { get; set; }
    public int Start { get; set; } // Minutes from midnight at the club
    public int Duration { get; set; }
    public int Amount { get; set; }
    public bool IsBlock { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? CancelledUtc { get; set; }
    public Payment Payment { get; set; }
    public string? CheckoutId { get; set; }
    public int CheckoutAttempt { get; set; }
    public List<Slot> Slots { get; set; } = [];
}

// A 90-minute reservation owns three consecutive rows. Cancelled bookings own none.
public sealed class Slot
{
    public int CourtId { get; set; }
    public DateOnly Date { get; set; }
    public int Minute { get; set; }
    public Guid BookingId { get; set; }
}

public sealed class Notice
{
    public long Id { get; set; }
    public required string Recipient { get; set; }
    public required string Subject { get; set; }
    public required string Body { get; set; }
    public DateTime? SentUtc { get; set; }
    public DateTime NextAttemptUtc { get; set; }
    public int Attempts { get; set; }
}
