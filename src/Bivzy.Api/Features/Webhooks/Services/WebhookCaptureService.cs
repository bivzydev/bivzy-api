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
            return freeStore.Add(webhookEvent);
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
            return freeStore.Get(hookId)
                .Where(webhookEvent => before is null || webhookEvent.ReceivedAt < before.Value)
                .Skip(skip)
                .Take(take)
                .Select(ToResponse)
                .ToArray();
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
        Task.FromResult(freeStore.RemoveExpired(cutoff));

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
}
