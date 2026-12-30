using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Webhooks.Contracts;

/// <summary>Credentials and display name for a new Bivzy Hooks account.</summary>
public sealed record RegisterHookUserRequest
{
    [Required(ErrorMessage = "Enter your email address."),
     EmailAddress(ErrorMessage = "Enter a valid email address."),
     MaxLength(256, ErrorMessage = "Use 256 characters or fewer.")]
    public required string Email { get; init; }

    [Required(ErrorMessage = "Enter your password."),
     MinLength(12, ErrorMessage = "Password must be at least 12 characters long."),
     MaxLength(128, ErrorMessage = "Password must be 128 characters or fewer."),
     RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).{12,128}$",
         ErrorMessage = "Password must include uppercase and lowercase letters, a number, and a special character.")]
    public required string Password { get; init; }

    [Required(ErrorMessage = "Enter your name."),
     MaxLength(100, ErrorMessage = "Use 100 characters or fewer.")]
    public required string DisplayName { get; init; }

    [Required(ErrorMessage = "Enter your team name."),
     MaxLength(100, ErrorMessage = "Use 100 characters or fewer.")]
    public required string TeamName { get; init; }
}

/// <summary>Credentials used to sign in to Bivzy Hooks.</summary>
public sealed record SignInHookUserRequest
{
    [Required(ErrorMessage = "Enter your email address."),
     EmailAddress(ErrorMessage = "Enter a valid email address."),
     MaxLength(256, ErrorMessage = "Use 256 characters or fewer.")]
    public required string Email { get; init; }

    [Required(ErrorMessage = "Enter your password."),
     MaxLength(128, ErrorMessage = "Password must be 128 characters or fewer.")]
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
public sealed record HookInvitationResponse(Guid Id, string InvitationUrl, DateTimeOffset ExpiresAt);

/// <summary>Pending team invitation summary.</summary>
public sealed record HookInvitationSummaryResponse(Guid Id, string Email, DateTimeOffset ExpiresAt);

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
    DateTimeOffset? CurrentPeriodEndsAt,
    bool FreeLaunchEnabled);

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
