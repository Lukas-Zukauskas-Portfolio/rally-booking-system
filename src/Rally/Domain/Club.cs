namespace Rally.Domain;

public record Reservation(int CourtId, DateOnly Date, int Start, int Duration);

public static class Club
{
    public const int Open = 7 * 60;
    public const int Close = 22 * 60;
    public const int Step = 30;
    public const int Horizon = 28;
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");
    public static readonly int[] Durations = [60, 90, 120];

    public static DateTime Now(TimeProvider clock) =>
        TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zone).DateTime;

    public static DateTime Local(DateOnly date, int minute) =>
        date.ToDateTime(TimeOnly.MinValue).AddMinutes(minute);

    public static DateTime Utc(DateOnly date, int minute) =>
        TimeZoneInfo.ConvertTimeToUtc(Local(date, minute), Zone);

    public static string Time(int minute) => $"{minute / 60:00}:{minute % 60:00}";

    public static bool InRange(DateOnly date, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        return date >= today && date < today.AddDays(Horizon);
    }

    public static string? Validate(Reservation request, DateTime now)
    {
        if (!InRange(request.Date, now))
            return $"Choose a date within the next {Horizon} days.";
        if (!Durations.Contains(request.Duration))
            return "Choose a 60, 90 or 120 minute session.";
        if (request.Start < Open || request.Start > Close - request.Duration || request.Start % Step != 0)
            return "Sessions must start on the hour or half-hour and finish by 22:00.";
        if (Local(request.Date, request.Start) <= now)
            return "That time has passed. Pick a later session.";
        return null;
    }

    public static int Price(int hourlyPrice, int duration) => hourlyPrice * duration / 60;

    public static IEnumerable<int> Minutes(int start, int duration) =>
        Enumerable.Range(0, duration / Step).Select(index => start + index * Step);

    public static List<Slot> Claim(Booking booking) =>
        Minutes(booking.Start, booking.Duration).Select(minute => new Slot
        {
            BookingId = booking.Id, CourtId = booking.CourtId, Date = booking.Date, Minute = minute
        }).ToList();
}
