namespace Bivzy.Api.Features.Webhooks.Models;

public sealed class HookBillingEvent
{
    public Guid Id { get; set; }
    public required string ProviderEventId { get; set; }
    public required string EventName { get; set; }
    public required string ProviderSubscriptionId { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
