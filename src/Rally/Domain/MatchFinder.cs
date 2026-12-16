namespace Rally.Domain;

public record Suggestion(DateOnly Date, int Start, int CourtId, string Court, string Sport, int Duration, int Amount);

public static class MatchFinder
{
    public const int Days = 7;
    public static readonly string[] Periods = ["All times", "Morning", "Afternoon", "Evening"];

    public static bool IsFree(HashSet<(int, DateOnly, int)> occupied, int courtId, DateOnly day,
        int start, int duration) =>
        Club.Minutes(start, duration).All(minute => !occupied.Contains((courtId, day, minute)));

    // Compare different start times first. When several courts are free, show the least expensive one.
    public static IEnumerable<Suggestion> Find(DateTime now, IEnumerable<Court> courts,
        HashSet<(int, DateOnly, int)> occupied, int duration, string period, int? budget)
    {
        var eligible = courts.Where(c => budget == null || Club.Price(c.HourlyPrice, duration) <= budget)
            .OrderBy(c => c.HourlyPrice).ThenBy(c => c.Id).ToList();
        if (eligible.Count == 0) yield break;

        var today = DateOnly.FromDateTime(now);
        for (int offset = 0; offset < Days; offset++)
        {
            var date = today.AddDays(offset);
            for (int start = Club.Open; start + duration <= Club.Close; start += Club.Step)
            {
                var window = start < 720 ? "Morning" : start < 1020 ? "Afternoon" : "Evening";
                if (period != "All times" && window != period) continue;
                if (Club.Local(date, start) <= now) continue;

                var court = eligible.FirstOrDefault(c => IsFree(occupied, c.Id, date, start, duration));
                if (court is null) continue;
                yield return new Suggestion(date, start, court.Id, court.Name, court.Sport,
                    duration, Club.Price(court.HourlyPrice, duration));
            }
        }
    }
}
