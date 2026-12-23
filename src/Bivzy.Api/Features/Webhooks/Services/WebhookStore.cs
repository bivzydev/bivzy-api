using System.Collections.Concurrent;
using Bivzy.Api.Features.Webhooks.Models;

namespace Bivzy.Api.Features.Webhooks.Services;

public sealed class WebhookStore
{
    public const int MaximumEventsPerHook = 50;

    private readonly ConcurrentDictionary<string, HookEvents> _events = new(StringComparer.Ordinal);

    public IReadOnlyList<WebhookEvent> Get(string hookId)
    {
        if (!_events.TryGetValue(hookId, out var hookEvents))
        {
            return [];
        }

        lock (hookEvents.Gate)
        {
            return hookEvents.Events.Reverse().ToArray();
        }
    }

    public WebhookEvent Add(WebhookEvent webhookEvent)
    {
        var hookEvents = _events.GetOrAdd(webhookEvent.HookId, _ => new HookEvents());
        lock (hookEvents.Gate)
        {
            hookEvents.Events.Enqueue(webhookEvent);
            hookEvents.LastReceivedAt = webhookEvent.ReceivedAt;

            while (hookEvents.Events.Count > MaximumEventsPerHook)
            {
                hookEvents.Events.Dequeue();
            }
        }

        return webhookEvent;
    }

    public void Clear(string hookId)
    {
        _events.TryRemove(hookId, out _);
    }

    public int RemoveExpired(DateTimeOffset cutoff)
    {
        var removed = 0;
        foreach (var (hookId, hookEvents) in _events)
        {
            lock (hookEvents.Gate)
            {
                if (hookEvents.LastReceivedAt >= cutoff)
                {
                    continue;
                }

                if (((ICollection<KeyValuePair<string, HookEvents>>)_events)
                    .Remove(new KeyValuePair<string, HookEvents>(hookId, hookEvents)))
                {
                    removed++;
                }
            }
        }

        return removed;
    }

    private sealed class HookEvents
    {
        public object Gate { get; } = new();
        public Queue<WebhookEvent> Events { get; } = new();
        public DateTimeOffset LastReceivedAt { get; set; } = DateTimeOffset.MinValue;
    }
}
