using System.Security.Cryptography;
using System.Text;
using Bivzy.Api.Features.Webhooks.Contracts;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks.Services;

public sealed class HookAuthenticationService(
    HooksDbContext dbContext,
    IPasswordHasher<HookUser> passwordHasher,
    TimeProvider timeProvider) : IHookAuthenticationService
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(14);

    public async Task<HookAuthResponse?> RegisterAsync(
        RegisterHookUserRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var normalizedEmail = email.ToUpperInvariant();
        if (await dbContext.Users.AnyAsync(user => user.NormalizedEmail == normalizedEmail, cancellationToken))
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var user = new HookUser
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            DisplayName = request.DisplayName.Trim(),
            PasswordHash = string.Empty,
            CreatedAt = now
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        var team = new HookTeam
        {
            Id = Guid.NewGuid(),
            Name = request.TeamName.Trim(),
            OwnerUserId = user.Id,
            CreatedAt = now
        };
        dbContext.Users.Add(user);
        dbContext.Teams.Add(team);
        dbContext.TeamMembers.Add(new HookTeamMember
        {
            TeamId = team.Id,
            UserId = user.Id,
            Role = "Owner",
            JoinedAt = now
        });

        var response = CreateSession(user, team, "Owner", now);
        await dbContext.SaveChangesAsync(cancellationToken);
        return response;
    }

    public async Task<HookAuthResponse?> SignInAsync(
        SignInHookUserRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await dbContext.Users
            .SingleOrDefaultAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken);
        if (user is null ||
            passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) ==
            PasswordVerificationResult.Failed)
        {
            return null;
        }

        var memberships = await dbContext.TeamMembers
            .Where(item => item.UserId == user.Id)
            .Join(dbContext.Teams, member => member.TeamId, team => team.Id,
                (member, team) => new { member.Role, Team = team })
            .ToArrayAsync(cancellationToken);
        var membership = memberships.OrderBy(item => item.Team.CreatedAt).FirstOrDefault();
        if (membership is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var response = CreateSession(user, membership.Team, membership.Role, now);
        await dbContext.SaveChangesAsync(cancellationToken);
        return response;
    }

    public async Task RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        await dbContext.Sessions
            .Where(session => session.Id == sessionId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private HookAuthResponse CreateSession(HookUser user, HookTeam team, string role, DateTimeOffset now)
    {
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var expiresAt = now.Add(SessionLifetime);
        dbContext.Sessions.Add(new HookSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
            ExpiresAt = expiresAt
        });
        return new HookAuthResponse(
            token,
            expiresAt,
            user.Id,
            user.Email,
            user.DisplayName,
            team.Id,
            team.Name,
            role);
    }
}
