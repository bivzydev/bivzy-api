using System.Security.Cryptography;
using System.Text;
using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Data;
using Bivzy.Api.Features.Invoices.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Invoices.Services;

public sealed class InvoiceAuthenticationService(
    InvoiceDbContext dbContext,
    IPasswordHasher<InvoiceUser> passwordHasher,
    TimeProvider timeProvider) : IInvoiceAuthenticationService
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);

    public async Task<InvoiceAuthenticationResult?> RegisterAsync(
        RegisterInvoiceAccountRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var normalizedEmail = email.ToUpperInvariant();
        if (await dbContext.Users.AnyAsync(
                user => user.NormalizedEmail == normalizedEmail,
                cancellationToken))
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var user = new InvoiceUser
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            DisplayName = request.DisplayName.Trim(),
            CreatedAt = now
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        var tenant = new InvoiceTenant
        {
            Id = Guid.NewGuid(),
            Name = request.BusinessName.Trim(),
            CreatedAt = now
        };
        var member = new InvoiceTenantMember
        {
            UserId = user.Id,
            TenantId = tenant.Id,
            Role = "Owner",
            JoinedAt = now
        };
        var result = CreateSession(now);

        dbContext.Users.Add(user);
        dbContext.Tenants.Add(tenant);
        dbContext.TenantMembers.Add(member);
        dbContext.Sessions.Add(new InvoiceSession
        {
            Id = result.SessionId,
            UserId = user.Id,
            TenantId = tenant.Id,
            TokenHash = HashToken(result.Token),
            CreatedAt = now,
            ExpiresAt = result.ExpiresAt
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (await dbContext.Users.AsNoTracking()
                    .AnyAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken))
            {
                return null;
            }

            throw;
        }

        return new InvoiceAuthenticationResult(
            result.Token,
            result.ExpiresAt,
            new InvoiceAuthResponse(
                user.Id,
                user.DisplayName,
                user.Email,
                tenant.Id,
                [new InvoiceTenantResponse(tenant.Id, tenant.Name, member.Role)]));
    }

    public async Task<InvoiceAuthenticationResult?> SignInAsync(
        SignInInvoiceAccountRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await dbContext.Users
            .SingleOrDefaultAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            return null;
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        }

        var memberships = await GetTenantMembershipsAsync(user.Id, cancellationToken);
        if (memberships.Count == 0)
        {
            return null;
        }

        var activeTenant = memberships[0];
        var now = timeProvider.GetUtcNow();
        var session = CreateSession(now);
        dbContext.Sessions.Add(new InvoiceSession
        {
            Id = session.SessionId,
            UserId = user.Id,
            TenantId = activeTenant.Tenant.Id,
            TokenHash = HashToken(session.Token),
            CreatedAt = now,
            ExpiresAt = session.ExpiresAt
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        return new InvoiceAuthenticationResult(
            session.Token,
            session.ExpiresAt,
            new InvoiceAuthResponse(
                user.Id,
                user.DisplayName,
                user.Email,
                activeTenant.Tenant.Id,
                memberships.Select(item =>
                    new InvoiceTenantResponse(item.Tenant.Id, item.Tenant.Name, item.Role)).ToArray()));
    }

    public async Task<InvoiceAuthenticatedSession?> ValidateSessionAsync(
        string token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 128)
        {
            return null;
        }

        var tokenHash = HashToken(token);
        var now = timeProvider.GetUtcNow();
        var session = await dbContext.Sessions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);
        if (session is null ||
            session.ExpiresAt <= now ||
            !await dbContext.TenantMembers.AsNoTracking().AnyAsync(
                member => member.UserId == session.UserId && member.TenantId == session.TenantId,
                cancellationToken))
        {
            return null;
        }

        return new InvoiceAuthenticatedSession(session.Id, session.UserId, session.TenantId);
    }

    public async Task<InvoiceAuthResponse?> GetAuthResponseAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var memberships = await GetTenantMembershipsAsync(userId, cancellationToken);
        if (!memberships.Any(item => item.Tenant.Id == tenantId))
        {
            return null;
        }

        return new InvoiceAuthResponse(
            user.Id,
            user.DisplayName,
            user.Email,
            tenantId,
            memberships.Select(item =>
                new InvoiceTenantResponse(item.Tenant.Id, item.Tenant.Name, item.Role)).ToArray());
    }

    public async Task RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        await dbContext.Sessions
            .Where(session => session.Id == sessionId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<(InvoiceTenant Tenant, string Role)>> GetTenantMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var memberships = await dbContext.TenantMembers.AsNoTracking()
            .Where(member => member.UserId == userId)
            .Join(
                dbContext.Tenants.AsNoTracking(),
                member => member.TenantId,
                tenant => tenant.Id,
                (member, tenant) => new { Tenant = tenant, member.Role })
            .OrderBy(item => item.Tenant.Name)
            .ToArrayAsync(cancellationToken);

        return memberships.Select(item => (item.Tenant, item.Role)).ToArray();
    }

    private static (Guid SessionId, string Token, DateTimeOffset ExpiresAt) CreateSession(DateTimeOffset now)
    {
        var expiresAt = now.Add(SessionLifetime);
        return (Guid.NewGuid(), WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)), expiresAt);
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
