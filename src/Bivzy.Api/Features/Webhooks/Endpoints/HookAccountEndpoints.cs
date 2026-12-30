using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Bivzy.Api.Features.Webhooks.Contracts;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Models;
using Bivzy.Api.Features.Webhooks.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks.Endpoints;

public static class HookAccountEndpoints
{
    public static WebApplication MapHookAccountEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/hooks/auth").WithTags("Hooks Accounts");
        auth.MapPost("/register", async Task<Results<Created<HookAuthResponse>, Conflict<string>>> (
                RegisterHookUserRequest request,
                IHookAuthenticationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.RegisterAsync(request, cancellationToken);
                return result is null
                    ? TypedResults.Conflict("An account with this email already exists.")
                    : TypedResults.Created("/api/hooks/auth/me", result);
            })
            .RequireRateLimiting("auth")
            .WithName("RegisterHookUser")
            .WithSummary("Create a Bivzy Hooks account and team")
            .ProducesValidationProblem();

        auth.MapPost("/login", async Task<Results<Ok<HookAuthResponse>, UnauthorizedHttpResult>> (
                SignInHookUserRequest request,
                IHookAuthenticationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.SignInAsync(request, cancellationToken);
                return result is null ? TypedResults.Unauthorized() : TypedResults.Ok(result);
            })
            .RequireRateLimiting("auth")
            .WithName("SignInHookUser")
            .WithSummary("Sign in to a Bivzy Hooks account")
            .ProducesValidationProblem();

        auth.MapGet("/me", async Task<Results<Ok<object>, UnauthorizedHttpResult>> (
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId))
                {
                    return TypedResults.Unauthorized();
                }

                var user = await dbContext.Users.AsNoTracking()
                    .Where(item => item.Id == userId)
                    .Select(item => new { item.Id, item.Email, item.DisplayName })
                    .SingleOrDefaultAsync(cancellationToken);
                return user is null ? TypedResults.Unauthorized() : TypedResults.Ok<object>(user);
            })
            .RequireAuthorization()
            .WithName("GetHookAccount")
            .WithSummary("Get the authenticated account");

        auth.MapGet("/teams", async Task<Results<Ok<IReadOnlyList<HookTeamResponse>>, UnauthorizedHttpResult>> (
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId))
                {
                    return TypedResults.Unauthorized();
                }

                var result = await dbContext.TeamMembers.AsNoTracking()
                    .Where(member => member.UserId == userId)
                    .Join(dbContext.Teams, member => member.TeamId, team => team.Id,
                        (member, team) => new { Team = team, member.Role })
                    .OrderBy(item => item.Team.Name)
                    .Select(item => new HookTeamResponse(item.Team.Id, item.Team.Name, item.Role))
                    .ToArrayAsync(cancellationToken);
                return TypedResults.Ok<IReadOnlyList<HookTeamResponse>>(result);
            })
            .RequireAuthorization()
            .WithName("GetHookAccountTeams")
            .WithSummary("List teams available to the authenticated account");

        auth.MapPost("/logout", async (
                ClaimsPrincipal principal,
                IHookAuthenticationService service,
                CancellationToken cancellationToken) =>
            {
                if (Guid.TryParse(principal.FindFirstValue("session_id"), out var sessionId))
                {
                    await service.RevokeSessionAsync(sessionId, cancellationToken);
                }

                return TypedResults.NoContent();
            })
            .RequireRateLimiting("write")
            .RequireAuthorization()
            .WithName("SignOutHookUser")
            .WithSummary("Revoke the current session");

        var teams = app.MapGroup("/api/hooks/teams").RequireAuthorization().WithTags("Hook Teams");
        teams.MapGet("/{teamId:guid}/members", async Task<Results<Ok<IReadOnlyList<HookTeamMemberResponse>>, NotFound>> (
                Guid teamId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                    !await dbContext.TeamMembers.AnyAsync(
                        member => member.UserId == userId && member.TeamId == teamId,
                        cancellationToken))
                {
                    return TypedResults.NotFound();
                }

                var members = await dbContext.TeamMembers.AsNoTracking()
                    .Where(member => member.TeamId == teamId)
                    .Join(dbContext.Users, member => member.UserId, user => user.Id,
                        (member, user) => new HookTeamMemberResponse(
                            user.Id, user.Email, user.DisplayName, member.Role))
                    .ToArrayAsync(cancellationToken);
                return TypedResults.Ok<IReadOnlyList<HookTeamMemberResponse>>(members);
            })
            .WithName("GetHookTeamMembers")
            .WithSummary("List members of a team");

        teams.MapGet("/{teamId:guid}/invitations", async Task<Results<Ok<IReadOnlyList<HookInvitationSummaryResponse>>, NotFound>> (
                Guid teamId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                    await access.GetAdministratorTeamAsync(userId, teamId, cancellationToken) is null ||
                    !await access.HasActiveProAsync(teamId, cancellationToken))
                {
                    return TypedResults.NotFound();
                }

                var now = timeProvider.GetUtcNow();
                var query = dbContext.Invitations.AsNoTracking()
                    .Where(invitation =>
                        invitation.TeamId == teamId &&
                        invitation.AcceptedAt == null);
                HookInvitation[] pendingInvitations;
                if (dbContext.Database.IsSqlite())
                {
                    pendingInvitations = (await query.ToArrayAsync(cancellationToken))
                        .Where(invitation => invitation.ExpiresAt > now)
                        .OrderBy(invitation => invitation.ExpiresAt)
                        .ToArray();
                }
                else
                {
                    pendingInvitations = await query
                        .Where(invitation => invitation.ExpiresAt > now)
                        .OrderBy(invitation => invitation.ExpiresAt)
                        .ToArrayAsync(cancellationToken);
                }
                var invitations = pendingInvitations
                    .Select(invitation => new HookInvitationSummaryResponse(
                        invitation.Id, invitation.Email, invitation.ExpiresAt))
                    .ToArray();
                return TypedResults.Ok<IReadOnlyList<HookInvitationSummaryResponse>>(invitations);
            })
            .WithName("GetHookTeamInvitations")
            .WithSummary("List pending invitations for a Pro team");

        teams.MapDelete("/{teamId:guid}/invitations/{invitationId:guid}", async Task<Results<NoContent, NotFound>> (
                Guid teamId,
                Guid invitationId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                    await access.GetAdministratorTeamAsync(userId, teamId, cancellationToken) is null ||
                    !await access.HasActiveProAsync(teamId, cancellationToken))
                {
                    return TypedResults.NotFound();
                }

                var invitation = await dbContext.Invitations.SingleOrDefaultAsync(
                    item => item.Id == invitationId &&
                            item.TeamId == teamId &&
                            item.AcceptedAt == null,
                    cancellationToken);
                if (invitation is null)
                {
                    return TypedResults.NotFound();
                }

                dbContext.Invitations.Remove(invitation);
                await dbContext.SaveChangesAsync(cancellationToken);
                return TypedResults.NoContent();
            })
            .RequireRateLimiting("write")
            .WithName("RevokeHookTeamInvitation")
            .WithSummary("Revoke a pending team invitation");

        teams.MapPost("/{teamId:guid}/invitations", async Task<Results<Ok<HookInvitationResponse>, NotFound, Conflict<string>>> (
                Guid teamId,
                CreateHookInvitationRequest request,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                IConfiguration configuration,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId))
                {
                    return TypedResults.NotFound();
                }

                var team = await access.GetAdministratorTeamAsync(userId, teamId, cancellationToken);
                if (team is null || !await access.HasActiveProAsync(teamId, cancellationToken))
                {
                    return TypedResults.NotFound();
                }

                var email = request.Email.Trim();
                var normalizedEmail = email.ToUpperInvariant();
                var existingUser = await dbContext.Users.AsNoTracking()
                    .SingleOrDefaultAsync(user => user.NormalizedEmail == normalizedEmail, cancellationToken);
                if (existingUser is not null &&
                    await dbContext.TeamMembers.AnyAsync(
                        member => member.TeamId == teamId && member.UserId == existingUser.Id,
                        cancellationToken))
                {
                    return TypedResults.Conflict("This user is already a team member.");
                }

                var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
                var invitationId = Guid.NewGuid();
                var expiresAt = timeProvider.GetUtcNow().AddDays(7);
                dbContext.Invitations.Add(new HookInvitation
                {
                    Id = invitationId,
                    TeamId = teamId,
                    Email = email,
                    TokenHash = HashToken(token),
                    ExpiresAt = expiresAt
                });
                await dbContext.SaveChangesAsync(cancellationToken);

                var frontend = configuration["Hooks:FrontendUrl"] ?? "https://hooks.bivzy.com";
                var invitationUrl = $"{frontend.TrimEnd('/')}/?invite={Uri.EscapeDataString(token)}";
                return TypedResults.Ok(new HookInvitationResponse(invitationId, invitationUrl, expiresAt));
            })
            .RequireRateLimiting("write")
            .WithName("CreateHookInvitation")
            .WithSummary("Create a seven-day team invitation link")
            .ProducesValidationProblem();

        teams.MapPost("/invitations/accept", async Task<Results<Ok<object>, NotFound, Conflict<string>>> (
                AcceptHookInvitationRequest request,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId))
                {
                    return TypedResults.NotFound();
                }

                var invitation = await dbContext.Invitations
                    .SingleOrDefaultAsync(item => item.TokenHash == HashToken(request.Token), cancellationToken);
                if (invitation is null ||
                    invitation.ExpiresAt <= timeProvider.GetUtcNow() ||
                    invitation.AcceptedAt is not null)
                {
                    return TypedResults.NotFound();
                }

                var user = await dbContext.Users.SingleAsync(item => item.Id == userId, cancellationToken);
                if (!string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
                {
                    return TypedResults.Conflict("Sign in with the email address that received this invitation.");
                }

                var isMember = await dbContext.TeamMembers.AnyAsync(
                    member => member.TeamId == invitation.TeamId && member.UserId == userId,
                    cancellationToken);
                if (isMember)
                {
                    return TypedResults.Conflict("This account is already a team member.");
                }

                dbContext.TeamMembers.Add(new HookTeamMember
                {
                    TeamId = invitation.TeamId,
                    UserId = userId,
                    Role = "Member",
                    JoinedAt = timeProvider.GetUtcNow()
                });
                invitation.AcceptedAt = timeProvider.GetUtcNow();
                await dbContext.SaveChangesAsync(cancellationToken);
                return TypedResults.Ok<object>(new { teamId = invitation.TeamId, joined = true });
            })
            .RequireRateLimiting("write")
            .WithName("AcceptHookInvitation")
            .WithSummary("Accept a team invitation");

        return app;
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
