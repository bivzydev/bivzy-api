namespace Bivzy.Api.Features.Webhooks.Models;

public sealed class HookTeam
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public Guid OwnerUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<HookTeamMember> Members { get; set; } = new List<HookTeamMember>();
}
