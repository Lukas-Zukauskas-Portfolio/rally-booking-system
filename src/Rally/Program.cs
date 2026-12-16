using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Rally.Data;
using Rally.Domain;
using Rally.Features;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
bool demo = builder.Environment.IsDevelopment() && config.GetValue<bool>("Demo");
string folder = Path.GetFullPath(config["DataDirectory"] ?? (demo ? "App_Data/demo" : "App_Data/club"));
Directory.CreateDirectory(folder);
var connection = new SqliteConnectionStringBuilder
{
    DataSource = Path.Combine(folder, "rally.db"), DefaultTimeout = 15, ForeignKeys = true
};
builder.Services.AddDbContext<ClubDb>(options => options.UseSqlite(connection.ToString()));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(folder, "keys")))
    .SetApplicationName(demo ? "Rally.Demo" : "Rally");
builder.Services.AddIdentity<Member, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 10;
    options.Password.RequireDigit = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
    options.Lockout.MaxFailedAccessAttempts = 6;
}).AddEntityFrameworkStores<ClubDb>();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = demo ? "Rally.Demo" : "Rally.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAntiforgery(o => o.HeaderName = "X-CSRF");
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("accounts", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<BookingService>();
builder.Services.AddSingleton(new ClubSettings(demo, folder, config["Stripe:SecretKey"], config["Stripe:ReturnOrigin"]));
builder.Services.AddHttpClient<Checkout>(client =>
{
    client.BaseAddress = new Uri("https://api.stripe.com/v1/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHostedService<ClubWorker>();

var app = builder.Build();
await Seed.InitializeAsync(app.Services, demo);
app.UseExceptionHandler();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "same-origin";
    ctx.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'; form-action 'self'";
    if (ctx.Request.Path.StartsWithSegments("/api") && ctx.Request.Path != "/api/session")
        ctx.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method)
        && !HttpMethods.IsHead(ctx.Request.Method)
        && !await ctx.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(ctx))
    {
        await Results.Problem("Refresh the page to renew your session.", statusCode: 400).ExecuteAsync(ctx);
        return;
    }
    await next();
});
app.MapOpenApi();
app.MapGet("/health", async (ClubDb db) =>
    await db.Database.CanConnectAsync() ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
var api = app.MapGroup("/api");
api.MapAccounts();
api.MapCourts();
api.MapReservations();
api.MapCheckout();
if (demo && config.GetValue<bool>("OpenBrowser"))
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        try
        {
            var local = app.Urls.Select(url => new Uri(url)).FirstOrDefault(uri => uri.IsLoopback);
            if (local != null)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(local.AbsoluteUri)
                    { UseShellExecute = true });
        }
        catch (Exception)
        {
            app.Logger.LogInformation("Open the local address above in your browser.");
        }
    });
}
app.Run();

public partial class Program { }
