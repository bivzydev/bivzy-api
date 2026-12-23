namespace Bivzy.Api.Features.Webhooks.Models;

public sealed class HookSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
