using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Rally.Data;
using Rally.Domain;

namespace Rally.Features;

public record ClubSettings(bool Demo, string Folder, string? StripeKey, string? ReturnOrigin)
{
    public bool StripeEnabled => StripeKey?.StartsWith("sk_test_", StringComparison.Ordinal) == true
        && Uri.TryCreate(ReturnOrigin, UriKind.Absolute, out var uri)
        && (uri.Scheme == "https" || uri.Scheme == "http" && uri.IsLoopback);
}

public record Credentials(string? Email, string? Password, string? Name = null);

public static class Accounts
{
    public static string MemberId(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException();

    public static void MapAccounts(this RouteGroupBuilder api)
    {
        api.MapGet("/session", async (HttpContext ctx, UserManager<Member> users, IAntiforgery csrf,
            TimeProvider clock, ClubSettings settings) =>
        {
            var user = await users.GetUserAsync(ctx.User);
            var now = Club.Now(clock);
            return Results.Ok(new
            {
                token = csrf.GetAndStoreTokens(ctx).RequestToken,
                user = user is null ? null : new { name = user.DisplayName, user.Email, admin = ctx.User.IsInRole(Seed.AdminRole) },
                settings.Demo, settings.StripeEnabled, today = DateOnly.FromDateTime(now),
                minute = now.Hour * 60 + now.Minute, horizon = Club.Horizon, durations = Club.Durations
            });
        }).WithTags("Accounts");

        var auth = api.MapGroup("/account").RequireRateLimiting("accounts").WithTags("Accounts");
        auth.MapPost("/register", async (Credentials input, UserManager<Member> users, SignInManager<Member> signIn) =>
        {
            string name = input.Name?.Trim() ?? "", email = input.Email?.Trim() ?? "";
            if (name.Length is < 2 or > 60 || name.Any(char.IsControl))
                return Bad("Enter a name between 2 and 60 characters.");
            if (email.Length > 200 || !new EmailAddressAttribute().IsValid(email)
                || email.EndsWith("@demo.example", StringComparison.OrdinalIgnoreCase))
                return Bad("Enter a valid email address.");
            if (input.Password?.Length is not (>= 10 and <= 128))
                return Bad("Use 10 to 128 characters for your password.");

            var member = new Member { DisplayName = name, Email = email, UserName = email };
            var result = await users.CreateAsync(member, input.Password);
            if (!result.Succeeded) return Bad("Could not register this address. Try signing in or use another email.");
            await signIn.SignInAsync(member, false);
            return Results.NoContent();
        });

        auth.MapPost("/login", async (Credentials input, SignInManager<Member> signIn) =>
        {
            if (input.Password?.Length is not (> 0 and <= 128) || input.Email?.Length is not (> 0 and <= 200))
                return Bad("Enter your email and password.");
            var result = await signIn.PasswordSignInAsync(input.Email.Trim(), input.Password, false, true);
            return result.Succeeded ? Results.NoContent() :
                Results.Problem("Sign-in failed. Check your details or try again later.", statusCode: 401);
        });
        auth.MapPost("/logout", async (SignInManager<Member> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization();

        auth.MapPost("/demo/{role}", async (string role, ClubSettings settings, UserManager<Member> users,
            SignInManager<Member> signIn) =>
        {
            if (!settings.Demo || role is not ("player" or "admin")) return Results.NotFound();
            var user = await users.FindByEmailAsync(role == "admin" ? Seed.Manager : Seed.Player);
            await signIn.SignInAsync(user!, false);
            return Results.NoContent();
        });
    }

    public static IResult Bad(string detail) => Results.Problem(detail, statusCode: 400);
}
