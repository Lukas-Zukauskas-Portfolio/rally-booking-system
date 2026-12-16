using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Rally.Data;
using Rally.Domain;

namespace Rally.Features;

// Test-mode only. The browser receives a hosted URL and never supplies a price or payment status.
public sealed class Checkout(HttpClient http, ClubSettings settings, ClubDb db, BookingService bookings)
{
    private sealed record Session(string Id, string? Url, string Status, bool Livemode, string Currency,
        [property: JsonPropertyName("payment_status")] string PaymentStatus,
        [property: JsonPropertyName("amount_total")] long Total,
        [property: JsonPropertyName("client_reference_id")] string Reference);

    public async Task<IResult> Start(Guid id, string user)
    {
        var b = await db.Bookings.AsNoTracking().Include(x => x.Court)
            .SingleOrDefaultAsync(x => x.Id == id && x.MemberId == user && !x.IsBlock);
        if (b is null || !settings.StripeEnabled) return Results.NotFound();
        if (b.CancelledUtc != null || b.Payment != Payment.Due)
            return BookingService.Conflict("This reservation no longer needs payment.");

        if (b.CheckoutId != null)
        {
            var current = await Get(b.CheckoutId);
            if (current.Status != "open") return await Apply(b.Id, current);
            return Results.Ok(new { current.Url });
        }

        var origin = new Uri(settings.ReturnOrigin!).GetLeftPart(UriPartial.Authority);
        var fields = new Dictionary<string, string>
        {
            ["mode"] = "payment", ["payment_method_types[0]"] = "card",
            ["success_url"] = $"{origin}/?return={b.Id}#mine",
            ["cancel_url"] = $"{origin}/?back={b.Id}#mine",
            ["client_reference_id"] = b.Id.ToString(),
            ["line_items[0][quantity]"] = "1",
            ["line_items[0][price_data][currency]"] = "nok",
            ["line_items[0][price_data][unit_amount]"] = (b.Amount * 100).ToString(),
            ["line_items[0][price_data][product_data][name]"] = $"{b.Court.Sport} · {b.Court.Name} · {b.Duration} min"
        };
        var session = await Send(HttpMethod.Post, "checkout/sessions", fields, $"rally-{id}-{b.CheckoutAttempt}");
        if (session.Livemode || session.Status != "open" || session.Url == null)
            return BookingService.Conflict("Checkout is unavailable. You can still pay at the club.");

        var changed = await db.Bookings.Where(x => x.Id == id && x.CancelledUtc == null &&
            x.Payment == Payment.Due && x.CheckoutId == null && x.CheckoutAttempt == b.CheckoutAttempt)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.CheckoutId, session.Id));
        return changed == 1 ? Results.Ok(new { session.Url }) : BookingService.Conflict("Refresh your booking.");
    }

    public async Task<IResult> Sync(Guid id, string? member = null, bool close = false)
    {
        if (!settings.StripeEnabled) return Results.NotFound();
        var b = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id &&
            (member == null || x.MemberId == member));
        if (b == null) return Results.NotFound();
        if (b.CheckoutId == null || b.Payment != Payment.Due) return Results.NoContent();
        var session = await Get(b.CheckoutId);
        if (close && session.Status == "open")
            session = await Send(HttpMethod.Post, $"checkout/sessions/{session.Id}/expire", []);
        return await Apply(b.Id, session);
    }

    private async Task<IResult> Apply(Guid id, Session session)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var b = await db.Bookings.Include(x => x.Member).Include(x => x.Court).SingleAsync(x => x.Id == id);
        if (b.Payment != Payment.Due || b.CheckoutId != session.Id) return Results.NoContent();
        if (session.Livemode || session.Currency != "nok" || session.Total != b.Amount * 100L
            || session.Reference != id.ToString()) return BookingService.Conflict("Checkout details do not match.");
        if (session.Status == "complete" && session.PaymentStatus == "paid")
        {
            b.Payment = Payment.Online;
            bookings.Notify(b, "Test payment received");
        }
        else if (session.Status == "expired")
        {
            b.CheckoutId = null;
            b.CheckoutAttempt++;
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.NoContent();
    }

    private Task<Session> Get(string id) => Send(HttpMethod.Get, $"checkout/sessions/{id}");

    private async Task<Session> Send(HttpMethod method, string path, Dictionary<string, string>? form = null,
        string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.StripeKey);
        if (key != null) request.Headers.Add("Idempotency-Key", key);
        if (form != null) request.Content = new FormUrlEncodedContent(form);
        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Session>() ?? throw new HttpRequestException();
    }
}

public static class CheckoutRoutes
{
    public static void MapCheckout(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/bookings/{id:guid}/checkout").WithTags("Stripe test")
            .RequireAuthorization().RequireRateLimiting("accounts");
        group.MapPost("/", (Guid id, ClaimsPrincipal user, Checkout checkout) => checkout.Start(id, user.MemberId()));
        group.MapPost("/sync", (Guid id, ClaimsPrincipal user, Checkout checkout) => checkout.Sync(id, user.MemberId()));
        group.MapPost("/close", (Guid id, ClaimsPrincipal user, Checkout checkout) => checkout.Sync(id, user.MemberId(), true));
    }
}
