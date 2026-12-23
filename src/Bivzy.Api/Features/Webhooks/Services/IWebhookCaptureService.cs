using Bivzy.Api.Features.Webhooks.Contracts;
using Bivzy.Api.Features.Webhooks.Models;

namespace Bivzy.Api.Features.Webhooks.Services;

public interface IWebhookCaptureService
{
    Task<WebhookEvent> CaptureAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken);
    Task<IReadOnlyList<WebhookEventResponse>> GetEventsAsync(
        string hookId,
        int skip,
        int take,
        DateTimeOffset? before,
        CancellationToken cancellationToken);
    Task ClearAsync(string hookId, CancellationToken cancellationToken);
    Task<int> RemoveExpiredPersistentEventsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
    Task<int> RemoveExpiredFreeHooksAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
