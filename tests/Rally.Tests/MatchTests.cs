using Rally.Domain;
using Xunit;

namespace Rally.Tests;

public sealed class MatchTests
{
    private static readonly DateTime Now = new(2026, 11, 10, 11, 25, 0);
    private static readonly Court[] Courts =
    [
        new() { Id = 1, Name = "One", Sport = "Tennis", Surface = "Hard", HourlyPrice = 280 },
        new() { Id = 2, Name = "Two", Sport = "Tennis", Surface = "Hard", HourlyPrice = 240 }
    ];

    [Fact]
    public void Picks_lowest_price_per_start_and_skips_partial_conflicts()
    {
        var today = DateOnly.FromDateTime(Now);
        var matches = MatchFinder.Find(Now, Courts, [(2, today, 720)], 60, "All times", null).Take(3).ToList();
        Assert.Equal([690, 720, 750], matches.Select(x => x.Start).ToArray());
        Assert.Equal([1, 1, 2], matches.Select(x => x.CourtId).ToArray());
    }

    [Fact]
    public void Budget_limits_the_whole_session_and_window_limits_the_start()
    {
        Assert.Empty(MatchFinder.Find(Now, Courts, [], 90, "Evening", 359));
        var result = MatchFinder.Find(Now, Courts, [], 90, "Evening", 360).ToList();
        Assert.Equal(1020, result.First().Start);
        Assert.Equal(1230, result.Last().Start);
        Assert.Equal(DateOnly.FromDateTime(Now.AddDays(6)), result.Last().Date);
        Assert.All(result, x => Assert.Equal(360, x.Amount));
    }
}
