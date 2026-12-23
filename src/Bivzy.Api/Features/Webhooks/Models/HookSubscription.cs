namespace Bivzy.Api.Features.Webhooks.Models;

public sealed class HookSubscription
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public required string ProviderSubscriptionId { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset? CurrentPeriodEndsAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
