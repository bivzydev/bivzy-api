using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Webhooks.Contracts;

/// <summary>Credentials and display name for a new Bivzy Hooks account.</summary>
public sealed record RegisterHookUserRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MinLength(12), MaxLength(128)]
    public required string Password { get; init; }

    [Required, MaxLength(100)]
    public required string DisplayName { get; init; }

    [Required, MaxLength(100)]
    public required string TeamName { get; init; }
}

/// <summary>Credentials used to sign in to Bivzy Hooks.</summary>
public sealed record SignInHookUserRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(128)]
    public required string Password { get; init; }
}

/// <summary>Authenticated account details and its bearer session token.</summary>
public sealed record HookAuthResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    Guid UserId,
    string Email,
    string DisplayName,
    Guid TeamId,
    string TeamName,
    string Role);

/// <summary>Creates a permanent custom catch URL in the selected team.</summary>
public sealed record CreateManagedHookRequest
{
    [Required, RegularExpression("^[a-zA-Z0-9][a-zA-Z0-9_-]{2,63}$")]
    public required string Slug { get; init; }
}

/// <summary>Permanent hook and its public capture URL.</summary>
public sealed record ManagedHookResponse(Guid Id, string Slug, string CatchUrl, DateTimeOffset CreatedAt);

/// <summary>Email address to invite to the team.</summary>
public sealed record CreateHookInvitationRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

/// <summary>Invitation link and its expiration time.</summary>
public sealed record HookInvitationResponse(string InvitationUrl, DateTimeOffset ExpiresAt);

/// <summary>Invitation token used to join a team.</summary>
public sealed record AcceptHookInvitationRequest
{
    [Required]
    public required string Token { get; init; }
}

/// <summary>Team member summary.</summary>
public sealed record HookTeamMemberResponse(Guid UserId, string Email, string DisplayName, string Role);

/// <summary>Team available to the authenticated account.</summary>
public sealed record HookTeamResponse(Guid Id, string Name, string Role);

/// <summary>Subscription checkout information returned by Razorpay.</summary>
public sealed record HookSubscriptionResponse(string SubscriptionId, string CheckoutUrl, string Status);

/// <summary>Current Pro subscription state for a team.</summary>
public sealed record HookSubscriptionStatusResponse(
    string Status,
    bool ProEnabled,
    DateTimeOffset? CurrentPeriodEndsAt);

/// <summary>Captured event details with the original request body preserved as Base64.</summary>
public sealed record WebhookEventResponse(
    Guid Id,
    string Method,
    string Path,
    string QueryString,
    IReadOnlyDictionary<string, string[]> Headers,
    string ContentType,
    string Body,
    string BodyBase64,
    string RemoteIpAddress,
    DateTimeOffset ReceivedAt);
