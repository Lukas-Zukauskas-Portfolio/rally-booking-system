using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Rally.Data;
using Rally.Domain;

namespace Rally.Features;

public sealed class ClubWorker(IServiceScopeFactory scopes, ClubSettings settings, IConfiguration config,
    TimeProvider clock, ILogger<ClubWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        int tick = 0;
        while (await timer.WaitForNextTickAsync(stop))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ClubDb>();
                var now = clock.GetUtcNow().UtcDateTime;
                var pending = await db.Notices.Where(n => n.SentUtc == null && n.NextAttemptUtc <= now && n.Attempts < 8)
                    .OrderBy(n => n.Id).Take(25).ToListAsync(stop);
                foreach (var notice in pending)
                {
                    try
                    {
                        await Deliver(notice, stop);
                        notice.SentUtc = clock.GetUtcNow().UtcDateTime;
                    }
                    catch (Exception ex) when (!stop.IsCancellationRequested)
                    {
                        notice.Attempts++;
                        notice.NextAttemptUtc = now.AddSeconds(10 * Math.Pow(2, notice.Attempts));
                        log.LogWarning(ex, "Failed to send notice {Id} on attempt {Attempt}", notice.Id, notice.Attempts);
                    }
                    await db.SaveChangesAsync(stop);
                }

                if (settings.StripeEnabled && ++tick % 10 == 0)
                {
                    var open = await db.Bookings.Where(b => b.CheckoutId != null && b.Payment == Payment.Due)
                        .Select(b => b.Id).ToListAsync(stop);
                    foreach (var id in open)
                    {
                        await using var paymentScope = scopes.CreateAsyncScope();
                        await paymentScope.ServiceProvider.GetRequiredService<Checkout>().Sync(id);
                    }
                }
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                log.LogError(ex, "Background processing failed. Will retry.");
            }
        }
    }

    private async Task Deliver(Notice notice, CancellationToken token)
    {
        using var client = new SmtpClient();
        var host = config["Mail:Host"];
        if (settings.Demo || string.IsNullOrWhiteSpace(host))
        {
            client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            client.PickupDirectoryLocation = Directory.CreateDirectory(Path.Combine(settings.Folder, "mail")).FullName;
        }
        else
        {
            client.Host = host;
            client.Port = config.GetValue("Mail:Port", 587);
            client.EnableSsl = true;
            client.Credentials = new NetworkCredential(config["Mail:Username"], config["Mail:Password"]);
        }
        using var mail = new MailMessage(config["Mail:From"]!, notice.Recipient, notice.Subject, notice.Body);
        await client.SendMailAsync(mail, token);
    }
}
