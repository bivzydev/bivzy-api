using Bivzy.Api.Features.Webhooks.Contracts;

namespace Bivzy.Api.Features.Webhooks.Services;

public interface IHookAuthenticationService
{
    Task<HookAuthResponse?> RegisterAsync(RegisterHookUserRequest request, CancellationToken cancellationToken);
    Task<HookAuthResponse?> SignInAsync(SignInHookUserRequest request, CancellationToken cancellationToken);
    Task RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken);
}
