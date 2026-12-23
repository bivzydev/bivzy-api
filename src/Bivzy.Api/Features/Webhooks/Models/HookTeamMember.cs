namespace Bivzy.Api.Features.Webhooks.Models;

public sealed class HookTeamMember
{
    public Guid TeamId { get; set; }
    public Guid UserId { get; set; }
    public required string Role { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
}
