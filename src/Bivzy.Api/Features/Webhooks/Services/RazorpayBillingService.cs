using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bivzy.Api.Features.Webhooks.Contracts;
using Microsoft.Extensions.Options;

namespace Bivzy.Api.Features.Webhooks.Services;

public sealed class RazorpayOptions
{
    public string? KeyId { get; set; }
    public string? KeySecret { get; set; }
    public string? PlanId { get; set; }
    public string? WebhookSecret { get; set; }
}

public sealed class RazorpayBillingService(
    IHttpClientFactory httpClientFactory,
    IOptions<RazorpayOptions> options)
{
    private readonly RazorpayOptions _options = options.Value;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.KeyId) &&
        !string.IsNullOrWhiteSpace(_options.KeySecret) &&
        !string.IsNullOrWhiteSpace(_options.PlanId);

    public bool IsWebhookConfigured => !string.IsNullOrWhiteSpace(_options.WebhookSecret);

    public string PublicKeyId => _options.KeyId ?? string.Empty;

    public async Task<HookSubscriptionResponse> CreateSubscriptionAsync(
        Guid teamId,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException(
                "Razorpay billing is not configured. Set Razorpay__KeyId, Razorpay__KeySecret, and Razorpay__PlanId.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.razorpay.com/v1/subscriptions");
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.KeyId}:{_options.KeySecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Content = JsonContent.Create(new
        {
            plan_id = _options.PlanId,
            customer_notify = 1,
            total_count = 120,
            notes = new { team_id = teamId.ToString() }
        });

        using var response = await httpClientFactory.CreateClient(nameof(RazorpayBillingService))
            .SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException("Razorpay did not create a subscription.");
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var subscriptionId = root.GetProperty("id").GetString()
            ?? throw new InvalidOperationException("Razorpay returned a subscription without an ID.");
        var checkoutUrl = root.TryGetProperty("short_url", out var shortUrl)
            ? shortUrl.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(checkoutUrl))
        {
            throw new InvalidOperationException("Razorpay returned a subscription without a checkout URL.");
        }

        return new HookSubscriptionResponse(subscriptionId, checkoutUrl, "created");
    }

    public async Task CancelSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("Razorpay billing is not configured.");
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://api.razorpay.com/v1/subscriptions/{Uri.EscapeDataString(subscriptionId)}/cancel")
        {
            Content = JsonContent.Create(new { cancel_at_cycle_end = 1 })
        };
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.KeyId}:{_options.KeySecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        using var response = await httpClientFactory.CreateClient(nameof(RazorpayBillingService))
            .SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException("Razorpay did not cancel the subscription.");
        }
    }

    public bool VerifyWebhookSignature(string rawBody, string signature)
    {
        if (!IsWebhookConfigured || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var key = Encoding.UTF8.GetBytes(_options.WebhookSecret!);
        var expected = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(rawBody));
        byte[] actual;
        try
        {
            actual = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return false;
        }

        return actual.Length == expected.Length && CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
