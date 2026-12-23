namespace Bivzy.Api.Features.Webhooks.Models;

public sealed class ManagedHook
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public required string Slug { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
