using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Rally.Domain;
using Rally.Features;
using Xunit;

namespace Rally.Tests;

// The HTTP double exercises application behaviour without a Stripe account or network access.
public sealed class CheckoutTests(TestClub club) : IClassFixture<TestClub>
{
    [Theory]
    [InlineData("paid", 24000, "Paid online")]
    [InlineData("expired", 24000, "Pay at club")]
    [InlineData("paid", 100, "Checkout open")]
    public async Task Only_matching_settled_sessions_mark_bookings_paid(string outcome, int total, string expected)
    {
        using var player = await club.Client();
        var response = await player.PostAsJsonAsync("/api/bookings",
            new Reservation(1, TestClub.Today.AddDays(total == 100 ? 10 : outcome == "expired" ? 11 : 12), 600, 60));
        var b = (await response.Content.ReadFromJsonAsync<BookingView>())!;
        using var handler = new StripeDouble(b.Id, total, outcome);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://payments.example/") };
        var settings = new ClubSettings(false, club.Folder, "sk_test_fake", "http://localhost:5180");
        using var scope = club.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<BookingService>();
        var db = scope.ServiceProvider.GetRequiredService<Rally.Data.ClubDb>();
        string member = db.Bookings.Where(x => x.Id == b.Id).Select(x => x.MemberId).Single();
        var checkout = new Checkout(http, settings, db, service);

        await checkout.Start(b.Id, member);
        Assert.Equal(HttpStatusCode.Conflict, (await player.DeleteAsync($"/api/bookings/{b.Id}")).StatusCode);
        await checkout.Sync(b.Id, member);
        await checkout.Sync(b.Id, member);
        var updated = await player.GetFromJsonAsync<BookingView>($"/api/bookings/{b.Id}");
        Assert.Equal(expected, updated!.Payment);
        Assert.Equal(expected == "Paid online" ? 1 : 0, db.Notices.Count(n =>
            n.Subject.Contains(b.Reference) && n.Subject.Contains("Test payment")));
    }

    private sealed class StripeDouble(Guid booking, int total, string outcome) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            var create = request.Method == HttpMethod.Post;
            if (create)
            {
                Assert.True(request.Headers.Contains("Idempotency-Key"));
                Assert.Contains("24000", await request.Content!.ReadAsStringAsync(stop));
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    id = $"cs_test_{booking}", url = "https://payments.example/checkout",
                    status = create ? "open" : outcome == "expired" ? "expired" : "complete",
                    payment_status = !create && outcome == "paid" ? "paid" : "unpaid",
                    livemode = false, currency = "nok", amount_total = total, client_reference_id = booking
                })
            };
        }
    }

    [Fact]
    public void Live_key_and_insecure_remote_return_origins_are_rejected()
    {
        Assert.False(new ClubSettings(false, "", "sk_live_fake", "https://example.org").StripeEnabled);
        Assert.False(new ClubSettings(false, "", "sk_test_fake", "http://example.org").StripeEnabled);
    }
}
