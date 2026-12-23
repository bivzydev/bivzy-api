using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Services;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks;

public sealed class WebhookHub(HooksDbContext dbContext, HookAccessService access) : Hub
{
    public async Task JoinHookGroup(string hookId)
    {
        if (string.IsNullOrWhiteSpace(hookId) || hookId.Length > 128)
        {
            throw new HubException("A hook ID is required.");
        }

        var managedHook = await dbContext.Hooks.AsNoTracking()
            .SingleOrDefaultAsync(hook => hook.Slug == hookId, Context.ConnectionAborted);
        if (managedHook is not null)
        {
            if (!Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
                await access.GetMemberTeamAsync(userId, managedHook.TeamId, Context.ConnectionAborted) is null ||
                !await access.HasActiveProAsync(managedHook.TeamId, Context.ConnectionAborted))
            {
                throw new HubException("You do not have access to this hook.");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, hookId, Context.ConnectionAborted);
    }

    public Task LeaveHookGroup(string hookId)
    {
        if (string.IsNullOrWhiteSpace(hookId))
        {
            return Task.CompletedTask;
        }

        return Groups.RemoveFromGroupAsync(Context.ConnectionId, hookId);
    }
}
