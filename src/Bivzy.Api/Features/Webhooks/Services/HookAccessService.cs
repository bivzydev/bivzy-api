using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Models;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks.Services;

public sealed class HookAccessService(
    HooksDbContext dbContext,
    TimeProvider timeProvider,
    IConfiguration configuration)
{
    public bool FreeLaunchEnabled =>
        bool.TryParse(configuration["Hooks:FreeLaunchEnabled"], out var enabled) && enabled;

    public Task<HookTeam?> GetMemberTeamAsync(Guid userId, Guid teamId, CancellationToken cancellationToken) =>
        dbContext.TeamMembers.AsNoTracking()
            .Where(member => member.UserId == userId && member.TeamId == teamId)
            .Join(dbContext.Teams, member => member.TeamId, team => team.Id, (_, team) => team)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<HookTeam?> GetAdministratorTeamAsync(Guid userId, Guid teamId, CancellationToken cancellationToken) =>
        dbContext.TeamMembers.AsNoTracking()
            .Where(member =>
                member.UserId == userId &&
                member.TeamId == teamId &&
                (member.Role == "Owner" || member.Role == "Admin"))
            .Join(dbContext.Teams, member => member.TeamId, team => team.Id, (_, team) => team)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> HasActiveProAsync(Guid teamId, CancellationToken cancellationToken)
    {
        if (FreeLaunchEnabled)
        {
            return true;
        }

        var subscription = await dbContext.Subscriptions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TeamId == teamId, cancellationToken);
        return subscription is not null &&
            (subscription.Status == "active" ||
             subscription.Status == "cancel_at_cycle_end" ||
             (subscription.Status == "cancelled" &&
              subscription.CurrentPeriodEndsAt is { } periodEnd &&
              periodEnd > timeProvider.GetUtcNow()));
    }
}
