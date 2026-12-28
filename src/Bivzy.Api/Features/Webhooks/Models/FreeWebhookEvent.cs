namespace Bivzy.Api.Features.Webhooks.Models;

public sealed class FreeWebhookEvent
{
    public Guid Id { get; set; }
    public required string HookId { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public required string Method { get; set; }
    public required string Path { get; set; }
    public required string QueryString { get; set; }
    public required string HeadersJson { get; set; }
    public required string ContentType { get; set; }
    public required byte[] Body { get; set; }
    public required string RemoteIpAddress { get; set; }
}
