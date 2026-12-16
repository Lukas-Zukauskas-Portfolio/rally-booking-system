using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Rally.Data;
using Rally.Domain;
using Rally.Features;
using Xunit;

namespace Rally.Tests;

// Every run uses the real migrations and a private, temporary SQLite file.
public sealed class TestClub : WebApplicationFactory<Program>
{
    private readonly string folder = Directory.CreateTempSubdirectory("rally-test-").FullName;
    public const string Password = "Local test passphrase 42!";
    public const string Manager = "admin@tests.example";
    public static readonly DateOnly Today = new(2026, 11, 10);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("DataDirectory", folder);
        builder.UseSetting("Admin:Email", Manager);
        builder.UseSetting("Admin:Password", Password);
        builder.UseSetting("Mail:Host", "");
        builder.UseSetting("Stripe:SecretKey", "");
        builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(new FixedClock()));
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 10, 7, 0, 0, TimeSpan.Zero);
    }

    public async Task<HttpClient> Client(bool admin = false, bool anonymous = false)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await RefreshToken(client);
        if (anonymous) return client;
        var email = admin ? Manager : $"{Guid.NewGuid():N}@tests.example";
        var action = admin ? "login" : "register";
        var response = await client.PostAsJsonAsync($"/api/account/{action}", new Credentials(email, Password, "Test Member"));
        response.EnsureSuccessStatusCode();
        await RefreshToken(client);
        return client;
    }

    public static async Task RefreshToken(HttpClient client)
    {
        var session = await client.GetFromJsonAsync<JsonElement>("/api/session");
        client.DefaultRequestHeaders.Remove("X-CSRF");
        client.DefaultRequestHeaders.Add("X-CSRF", session.GetProperty("token").GetString());
    }

    public string Folder => folder;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}

public sealed class ApiTests(TestClub club) : IClassFixture<TestClub>
{
    private static Reservation Slot(int day, int minute = 600, int duration = 60) =>
        new(1, TestClub.Today.AddDays(day), minute, duration);

    private static async Task<BookingView> Book(HttpClient client, Reservation request)
    {
        var response = await client.PostAsJsonAsync("/api/bookings", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookingView>())!;
    }

    [Fact]
    public async Task Health_and_OpenAPI_are_available_on_a_new_database()
    {
        using var client = club.CreateClient();
        var doc = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(doc.GetProperty("paths").TryGetProperty("/api/suggestions", out _));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Suggestions_query_uses_prices_and_availability()
    {
        using var player = await club.Client();
        const string path = "/api/suggestions?sport=Tennis&duration=90&period=Afternoon&budget=360";
        var suggested = await player.GetFromJsonAsync<Suggestion[]>(path);
        Assert.Equal(4, suggested!.Length);
        var first = suggested.First();
        Assert.Equal(720, first.Start);
        Assert.Equal(1, first.CourtId);
        await Book(player, new Reservation(first.CourtId, first.Date, first.Start, first.Duration));
        var updated = await player.GetFromJsonAsync<Suggestion[]>(path);
        Assert.Equal(3, updated!.First().CourtId);
    }

    [Fact]
    public async Task One_of_twenty_simultaneous_requests_wins()
    {
        using var a = await club.Client();
        using var b = await club.Client();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var jobs = Enumerable.Range(0, 20).Select(async i =>
        {
            await start.Task;
            var client = i % 2 == 0 ? a : b;
            using var response = await client.PostAsJsonAsync("/api/bookings", Slot(1));
            return response.StatusCode;
        }).ToArray();
        start.SetResult();
        var outcomes = await Task.WhenAll(jobs);
        Assert.Single(outcomes, status => status == HttpStatusCode.Created);
        Assert.Equal(19, outcomes.Count(status => status == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Overlap_is_rejected_but_neighbour_and_other_court_are_available()
    {
        using var player = await club.Client();
        var booking = await Book(player, Slot(2, 600, 90));
        Assert.Equal(360, booking.Amount);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync("/api/bookings", Slot(2, 660))).StatusCode);
        await Book(player, Slot(2, 690));
        await Book(player, Slot(2) with { CourtId = 2 });
        var rows = await player.GetFromJsonAsync<JsonElement>("/api/availability?date=2026-11-12&sport=Tennis&duration=60");
        var starts = rows[0].GetProperty("times").EnumerateArray().ToDictionary(
            t => t.GetProperty("start").GetInt32(), t => t.GetProperty("available").GetBoolean());
        Assert.False(starts[570]);
        Assert.False(starts[660]);
        Assert.True(starts[750]);
    }

    [Fact]
    public async Task Failed_move_restores_original_then_successful_move_frees_it()
    {
        using var player = await club.Client();
        var original = await Book(player, Slot(3));
        await Book(player, Slot(3,720));
        var path = $"/api/bookings/{original.Id}";
        Assert.Equal(HttpStatusCode.Conflict, (await player.PutAsJsonAsync(path, Slot(3,690))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync("/api/bookings", Slot(3))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await player.PutAsJsonAsync(path, Slot(3,630))).StatusCode);
        await Book(player, Slot(3,570));
        Assert.Equal(HttpStatusCode.NoContent, (await player.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await player.DeleteAsync(path)).StatusCode);
        await Book(player, Slot(3,630));
    }

    [Fact]
    public async Task Ownership_and_management_roles_are_enforced()
    {
        using var owner = await club.Client();
        using var other = await club.Client();
        var b = await Book(owner, Slot(4));
        string url = $"/api/bookings/{b.Id}";
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(url, Slot(4,720))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(url + "/calendar")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/admin/day?date=2026-11-14")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("/api/admin/blocks", Slot(4,720))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync(url + "/checkout", null)).StatusCode);
        Assert.Contains("DTSTART:20261114T090000Z", await owner.GetStringAsync(url + "/calendar"));
    }

    [Fact]
    public async Task Admin_closure_payment_and_refund_update_the_day_report()
    {
        using var manager = await club.Client(admin: true);
        using var player = await club.Client();
        var block = await manager.PostAsJsonAsync("/api/admin/blocks", Slot(5));
        var closed = await block.Content.ReadFromJsonAsync<BookingView>();
        Assert.True(closed!.Block);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync("/api/bookings", Slot(5))).StatusCode);
        (await manager.DeleteAsync($"/api/bookings/{closed.Id}")).EnsureSuccessStatusCode();
        var b = await Book(player, Slot(5));
        var settle = $"/api/admin/settle/{b.Id}";
        (await manager.PostAsync(settle, null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync(settle, null)).StatusCode);
        var day = await manager.GetFromJsonAsync<JsonElement>("/api/admin/day?date=2026-11-15");
        Assert.Equal(1, day.GetProperty("count").GetInt32());
        Assert.Equal(240, day.GetProperty("paid").GetInt32());
        (await player.DeleteAsync($"/api/bookings/{b.Id}")).EnsureSuccessStatusCode();
        (await manager.PostAsync(settle, null)).EnsureSuccessStatusCode();
        var result = await player.GetFromJsonAsync<BookingView>($"/api/bookings/{b.Id}");
        Assert.Equal("Refunded", result!.Payment);
    }

    [Fact]
    public async Task Invalid_inputs_and_missing_tokens_are_rejected()
    {
        using var guest = await club.Client(anonymous: true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/bookings", Slot(6))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.PostAsync("/api/account/demo/admin", null)).StatusCode);
        using var player = await club.Client();
        foreach (var request in new[] { Slot(-1), Slot(28), Slot(0,480), Slot(6,500), Slot(6,600,20), Slot(6) with { CourtId = 99 } })
            Assert.Equal(HttpStatusCode.BadRequest, (await player.PostAsJsonAsync("/api/bookings", request)).StatusCode);
        player.DefaultRequestHeaders.Remove("X-CSRF");
        Assert.Equal(HttpStatusCode.BadRequest, (await player.PostAsJsonAsync("/api/bookings", Slot(6))).StatusCode);
    }

    [Fact]
    public async Task Cannot_set_own_price_and_confirmation_is_queued()
    {
        using var player = await club.Client();
        var response = await player.PostAsJsonAsync("/api/bookings",
            new { courtId = 2, date = "2026-11-17", start = 600, duration = 120, amount = 1, payment = 2 });
        var b = await response.Content.ReadFromJsonAsync<BookingView>();
        Assert.Equal(560, b!.Amount);
        Assert.Equal("Pay at club", b.Payment);
        using var scope = club.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClubDb>();
        Assert.True(db.Notices.Any(n => n.Subject.Contains(b.Reference)));
    }
}
