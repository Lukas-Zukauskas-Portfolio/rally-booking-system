using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Rally.Domain;

namespace Rally.Data;

public static class Seed
{
    public const string Player = "player@demo.example";
    public const string Manager = "manager@demo.example";
    public const string AdminRole = "Admin";

    public static async Task InitializeAsync(IServiceProvider services, bool demo)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var db = provider.GetRequiredService<ClubDb>();
        await db.Database.MigrateAsync();

        var users = provider.GetRequiredService<UserManager<Member>>();
        var roles = provider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync(AdminRole))
            Check(await roles.CreateAsync(new IdentityRole(AdminRole)));

        if (!await db.Courts.AnyAsync())
        {
            db.Courts.AddRange(
                Room(1, "Tennis", "Hard", 240), Room(2, "Tennis", "Clay", 280),
                Room(3, "Tennis", "Hard", 240), Room(4, "Padel", "Turf", 360),
                Room(5, "Padel", "Turf", 320), Room(6, "Padel", "Turf", 360),
                Room(7, "Squash", "Wood", 180), Room(8, "Squash", "Wood", 180));
            await db.SaveChangesAsync();
        }

        if (!demo)
        {
            var config = provider.GetRequiredService<IConfiguration>();
            var email = config["Admin:Email"];
            var password = config["Admin:Password"];
            if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password))
                await EnsureUser(users, email, "Club manager", true, password);
            return;
        }

        await EnsureUser(users, Manager, "Ingrid Berg", true);
        await EnsureUser(users, Player, "Alex Hansen", false);
        var guest = await EnsureUser(users, "guest@demo.example", "Club guest", false);
        if (await db.Bookings.AnyAsync()) return;

        // Only populate a new demo database. A restart never recreates cancelled sessions.
        var now = provider.GetRequiredService<TimeProvider>().GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Club.Zone).DateTime);
        var random = new Random(731);
        foreach (var court in await db.Courts.OrderBy(c => c.Id).ToListAsync())
        for (int day = 0; day < 14; day++)
        for (int period = 0; period < 5; period++)
        {
            int start = Club.Open + period * 180 + random.Next(0, 5) * Club.Step;
            var booking = new Booking
            {
                MemberId = guest.Id, CourtId = court.Id, Date = today.AddDays(day),
                Start = start, Duration = 60, Amount = court.HourlyPrice,
                CreatedUtc = now.UtcDateTime, Payment = period % 2 == 0 ? Payment.AtDesk : Payment.Due
            };
            booking.Slots = Club.Claim(booking);
            db.Bookings.Add(booking);
        }
        await db.SaveChangesAsync();
    }

    private static Court Room(int number, string sport, string surface, int price) => new()
    {
        Id = number, Name = $"Court {number:00}", Sport = sport, Surface = surface, HourlyPrice = price
    };

    private static async Task<Member> EnsureUser(UserManager<Member> users, string email, string name,
        bool admin, string? password = null)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new Member { UserName = email, Email = email, DisplayName = name };
            Check(password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password));
            if (admin) Check(await users.AddToRoleAsync(user, AdminRole));
        }
        else if (admin && !await users.IsInRoleAsync(user, AdminRole))
        {
            throw new InvalidOperationException("The configured admin email already belongs to a player.");
        }
        return user;
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
