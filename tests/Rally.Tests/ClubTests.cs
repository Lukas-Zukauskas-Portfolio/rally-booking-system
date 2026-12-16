using Rally.Domain;
using Xunit;

namespace Rally.Tests;

public sealed class ClubTests
{
    private static readonly DateOnly Day = new(2026, 11, 10);
    private static readonly DateTime Now = new(2026, 11, 10, 7, 0, 0);

    [Theory]
    [InlineData(0, 420, 60, false)]   // Already starting
    [InlineData(0, 450, 60, true)]
    [InlineData(1, 390, 60, false)]   // Opens at 07:00
    [InlineData(1, 420, 120, true)]
    [InlineData(1, 421, 60, false)]
    [InlineData(1, 420, 30, false)]
    [InlineData(1, 1230, 90, true)]   // Ends at 22:00
    [InlineData(1, 1260, 90, false)]
    [InlineData(-1, 600, 60, false)]
    [InlineData(27, 600, 60, true)]
    [InlineData(28, 600, 60, false)]
    [InlineData(1, int.MaxValue, 60, false)]
    public void Validates_start_duration_and_booking_window(int days, int start, int duration, bool valid)
    {
        var request = new Reservation(1, Day.AddDays(days), start, duration);
        Assert.Equal(valid, Club.Validate(request, Now) == null);
    }

    [Fact]
    public void Reservation_owns_only_its_half_open_interval()
    {
        Assert.Equal([480, 510, 540], Club.Minutes(480, 90).ToArray());
        Assert.Empty(Club.Minutes(480, 90).Intersect(Club.Minutes(570, 60)));
        Assert.Equal(360, Club.Price(240, 90));
    }

    [Theory]
    [InlineData(1, 11)]
    [InlineData(7, 10)]
    public void Noon_in_Oslo_follows_daylight_saving(int month, int utcHour)
    {
        var utc = Club.Utc(new DateOnly(2026, month, 15), 720);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Equal(utcHour, utc.Hour);
    }
}
