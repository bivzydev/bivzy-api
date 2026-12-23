namespace Bivzy.Api.Features.Webhooks.Models;

public sealed record WebhookEvent(
    Guid Id,
    string HookId,
    string Method,
    string Path,
    string QueryString,
    IReadOnlyDictionary<string, string[]> Headers,
    string ContentType,
    string Body,
    string BodyBase64,
    string RemoteIpAddress,
    DateTimeOffset ReceivedAt);
