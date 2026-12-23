using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Services;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks.Services;

public sealed class WebhookCleanupService(
    IServiceScopeFactory scopeFactory,
    ILogger<WebhookCleanupService> logger,
    TimeProvider timeProvider) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CleanupInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var captureService = scope.ServiceProvider.GetRequiredService<IWebhookCaptureService>();
                var cutoff = timeProvider.GetUtcNow().AddHours(-24);
                var removedFreeHooks = await captureService.RemoveExpiredFreeHooksAsync(cutoff, stoppingToken);
                var removedProEvents = await captureService.RemoveExpiredPersistentEventsAsync(
                    timeProvider.GetUtcNow().AddDays(-30),
                    stoppingToken);
                var dbContext = scope.ServiceProvider.GetRequiredService<HooksDbContext>();
                var now = timeProvider.GetUtcNow();
                int expiredSessions;
                int expiredInvitations;
                if (dbContext.Database.IsSqlite())
                {
                    var sessions = await dbContext.Sessions.ToArrayAsync(stoppingToken);
                    var invitations = await dbContext.Invitations.ToArrayAsync(stoppingToken);
                    var staleSessions = sessions.Where(session => session.ExpiresAt < now).ToArray();
                    var staleInvitations = invitations
                        .Where(invitation => invitation.ExpiresAt < now || invitation.AcceptedAt is not null)
                        .ToArray();
                    dbContext.RemoveRange(staleSessions);
                    dbContext.RemoveRange(staleInvitations);
                    await dbContext.SaveChangesAsync(stoppingToken);
                    expiredSessions = staleSessions.Length;
                    expiredInvitations = staleInvitations.Length;
                }
                else
                {
                    expiredSessions = await dbContext.Sessions
                        .Where(session => session.ExpiresAt < now)
                        .ExecuteDeleteAsync(stoppingToken);
                    expiredInvitations = await dbContext.Invitations
                        .Where(invitation => invitation.ExpiresAt < now || invitation.AcceptedAt != null)
                        .ExecuteDeleteAsync(stoppingToken);
                }

                logger.LogInformation(
                    "Hooks cleanup removed {FreeHooks} free hooks, {ProEvents} Pro events, {Sessions} sessions, and {Invitations} invitations.",
                    removedFreeHooks,
                    removedProEvents,
                    expiredSessions,
                    expiredInvitations);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Webhook retention cleanup failed.");
            }
        }
    }
}
