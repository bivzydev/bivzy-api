using System.Text;
using System.Text.Json;
using Bivzy.Api.Features.Webhooks.Contracts;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Models;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks.Services;

public sealed class WebhookCaptureService(HooksDbContext dbContext, WebhookStore freeStore) : IWebhookCaptureService
{
    public async Task<WebhookEvent> CaptureAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken)
    {
        var managedHook = await dbContext.Hooks
            .SingleOrDefaultAsync(hook => hook.Slug == webhookEvent.HookId, cancellationToken);
        if (managedHook is null)
        {
            freeStore.Add(webhookEvent);
            dbContext.FreeEvents.Add(new FreeWebhookEvent
            {
                Id = webhookEvent.Id,
                HookId = webhookEvent.HookId,
                ReceivedAt = webhookEvent.ReceivedAt,
                Method = webhookEvent.Method,
                Path = webhookEvent.Path,
                QueryString = webhookEvent.QueryString,
                HeadersJson = JsonSerializer.Serialize(webhookEvent.Headers),
                ContentType = webhookEvent.ContentType,
                Body = Convert.FromBase64String(webhookEvent.BodyBase64),
                RemoteIpAddress = webhookEvent.RemoteIpAddress
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await TrimFreeEventsAsync(webhookEvent.HookId, cancellationToken);
            return webhookEvent;
        }

        dbContext.Events.Add(new StoredWebhookEvent
        {
            Id = webhookEvent.Id,
            HookId = managedHook.Id,
            ReceivedAt = webhookEvent.ReceivedAt,
            Method = webhookEvent.Method,
            Path = webhookEvent.Path,
            QueryString = webhookEvent.QueryString,
            HeadersJson = JsonSerializer.Serialize(webhookEvent.Headers),
            ContentType = webhookEvent.ContentType,
            Body = Convert.FromBase64String(webhookEvent.BodyBase64),
            RemoteIpAddress = webhookEvent.RemoteIpAddress
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        return webhookEvent;
    }

    public async Task<IReadOnlyList<WebhookEventResponse>> GetEventsAsync(
        string hookId,
        int skip,
        int take,
        DateTimeOffset? before,
        CancellationToken cancellationToken)
    {
        var managedHook = await dbContext.Hooks.AsNoTracking()
            .SingleOrDefaultAsync(hook => hook.Slug == hookId, cancellationToken);
        if (managedHook is null)
        {
            FreeWebhookEvent[] freeRows;
            if (dbContext.Database.IsSqlite())
            {
                var allRows = await dbContext.FreeEvents.AsNoTracking()
                    .Where(eventRow => eventRow.HookId == hookId)
                    .ToArrayAsync(cancellationToken);
                freeRows = allRows
                    .Where(eventRow => before is null || eventRow.ReceivedAt < before.Value)
                    .OrderByDescending(eventRow => eventRow.ReceivedAt)
                    .Skip(skip)
                    .Take(take)
                    .ToArray();
            }
            else
            {
                var freeQuery = dbContext.FreeEvents.AsNoTracking()
                    .Where(eventRow => eventRow.HookId == hookId);
                if (before is not null)
                {
                    freeQuery = freeQuery.Where(eventRow => eventRow.ReceivedAt < before.Value);
                }

                freeRows = await freeQuery
                    .OrderByDescending(eventRow => eventRow.ReceivedAt)
                    .Skip(skip)
                    .Take(take)
                    .ToArrayAsync(cancellationToken);
            }
            return freeRows.Select(ToResponse).ToArray();
        }

        var query = dbContext.Events.AsNoTracking().Where(eventRow => eventRow.HookId == managedHook.Id);
        StoredWebhookEvent[] rows;
        if (dbContext.Database.IsSqlite())
        {
            var allRows = await query.ToArrayAsync(cancellationToken);
            rows = allRows
                .Where(eventRow => before is null || eventRow.ReceivedAt < before.Value)
                .OrderByDescending(eventRow => eventRow.ReceivedAt)
                .Skip(skip)
                .Take(take)
                .ToArray();
        }
        else
        {
            if (before is not null)
            {
                query = query.Where(eventRow => eventRow.ReceivedAt < before.Value);
            }

            rows = await query
                .OrderByDescending(eventRow => eventRow.ReceivedAt)
                .Skip(skip)
                .Take(take)
                .ToArrayAsync(cancellationToken);
        }
        return rows.Select(ToResponse).ToArray();
    }

    public async Task ClearAsync(string hookId, CancellationToken cancellationToken)
    {
        var managedHook = await dbContext.Hooks
            .SingleOrDefaultAsync(hook => hook.Slug == hookId, cancellationToken);
        if (managedHook is null)
        {
            freeStore.Clear(hookId);
            await dbContext.FreeEvents
                .Where(eventRow => eventRow.HookId == hookId)
                .ExecuteDeleteAsync(cancellationToken);
            return;
        }

        await dbContext.Events
            .Where(eventRow => eventRow.HookId == managedHook.Id)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> RemoveExpiredPersistentEventsAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsSqlite())
        {
            return await dbContext.Events
                .Where(eventRow => eventRow.ReceivedAt < cutoff)
                .ExecuteDeleteAsync(cancellationToken);
        }

        var allEvents = await dbContext.Events.ToArrayAsync(cancellationToken);
        var expired = allEvents.Where(eventRow => eventRow.ReceivedAt < cutoff).ToArray();
        if (expired.Length == 0)
        {
            return 0;
        }

        dbContext.Events.RemoveRange(expired);
        return await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<int> RemoveExpiredFreeHooksAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        RemoveExpiredFreeEventsAsync(cutoff, cancellationToken);

    private static WebhookEventResponse ToResponse(WebhookEvent webhookEvent) =>
        new(
            webhookEvent.Id,
            webhookEvent.Method,
            webhookEvent.Path,
            webhookEvent.QueryString,
            webhookEvent.Headers,
            webhookEvent.ContentType,
            webhookEvent.Body,
            webhookEvent.BodyBase64,
            webhookEvent.RemoteIpAddress,
            webhookEvent.ReceivedAt);

    private static WebhookEventResponse ToResponse(StoredWebhookEvent eventRow)
    {
        var bodyBase64 = Convert.ToBase64String(eventRow.Body);
        return new WebhookEventResponse(
            eventRow.Id,
            eventRow.Method,
            eventRow.Path,
            eventRow.QueryString,
            JsonSerializer.Deserialize<Dictionary<string, string[]>>(eventRow.HeadersJson) ?? [],
            eventRow.ContentType,
            Encoding.UTF8.GetString(eventRow.Body),
            bodyBase64,
            eventRow.RemoteIpAddress,
            eventRow.ReceivedAt);
    }

    private static WebhookEventResponse ToResponse(FreeWebhookEvent eventRow)
    {
        var bodyBase64 = Convert.ToBase64String(eventRow.Body);
        return new WebhookEventResponse(
            eventRow.Id,
            eventRow.Method,
            eventRow.Path,
            eventRow.QueryString,
            JsonSerializer.Deserialize<Dictionary<string, string[]>>(eventRow.HeadersJson) ?? [],
            eventRow.ContentType,
            Encoding.UTF8.GetString(eventRow.Body),
            bodyBase64,
            eventRow.RemoteIpAddress,
            eventRow.ReceivedAt);
    }

    private async Task TrimFreeEventsAsync(string hookId, CancellationToken cancellationToken)
    {
        FreeWebhookEvent[] excess;
        if (dbContext.Database.IsSqlite())
        {
            var allRows = await dbContext.FreeEvents
                .Where(eventRow => eventRow.HookId == hookId)
                .ToArrayAsync(cancellationToken);
            excess = allRows
                .OrderByDescending(eventRow => eventRow.ReceivedAt)
                .Skip(WebhookStore.MaximumEventsPerHook)
                .ToArray();
        }
        else
        {
            excess = await dbContext.FreeEvents
                .Where(eventRow => eventRow.HookId == hookId)
                .OrderByDescending(eventRow => eventRow.ReceivedAt)
                .Skip(WebhookStore.MaximumEventsPerHook)
                .ToArrayAsync(cancellationToken);
        }
        if (excess.Length == 0)
        {
            return;
        }

        dbContext.FreeEvents.RemoveRange(excess);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<int> RemoveExpiredFreeEventsAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken)
    {
        freeStore.RemoveExpired(cutoff);
        if (dbContext.Database.IsSqlite())
        {
            var allEvents = await dbContext.FreeEvents.ToArrayAsync(cancellationToken);
            var expired = allEvents
                .Where(eventRow => eventRow.ReceivedAt < cutoff)
                .ToArray();
            dbContext.FreeEvents.RemoveRange(expired);
            await dbContext.SaveChangesAsync(cancellationToken);
            return expired.Length;
        }

        return await dbContext.FreeEvents
            .Where(eventRow => eventRow.ReceivedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
