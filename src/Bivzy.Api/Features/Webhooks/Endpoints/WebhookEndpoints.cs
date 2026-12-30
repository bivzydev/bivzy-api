using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bivzy.Api.Features.Webhooks.Contracts;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Models;
using Bivzy.Api.Features.Webhooks.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks.Endpoints;

public static class WebhookEndpoints
{
    public const int MaximumBodyBytes = 1024 * 1024;
    private static readonly string[] CaptureMethods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    public static WebApplication MapWebhookEndpoints(this WebApplication app)
    {
        app.MapMethods("/catch/{hookId}", CaptureMethods, CaptureAsync)
            .AllowAnonymous()
            .RequireRateLimiting("capture")
            .WithTags("Webhooks")
            .WithName("CaptureWebhook")
            .WithSummary("Capture an incoming webhook request")
            .WithDescription("Accepts GET, POST, PUT, PATCH, and DELETE requests up to 1 MiB.")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status413PayloadTooLarge);

        app.MapGet("/api/hooks/{hookId}/events", GetEventsAsync)
            .AllowAnonymous()
            .RequireRateLimiting("capture")
            .WithTags("Webhooks")
            .WithName("GetWebhookEvents")
            .WithSummary("Get captured events for a free or Pro hook")
            .Produces<IReadOnlyList<WebhookEventResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        app.MapDelete("/api/hooks/{hookId}/events", ClearEventsAsync)
            .AllowAnonymous()
            .RequireRateLimiting("write")
            .WithTags("Webhooks")
            .WithName("ClearWebhookEvents")
            .WithSummary("Clear captured events for a free or Pro hook")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        var proHooks = app.MapGroup("/api/pro/hooks")
            .RequireAuthorization()
            .WithTags("Pro Hooks");

        proHooks.MapGet("/", async Task<Results<Ok<IReadOnlyList<ManagedHookResponse>>, NotFound>> (
                Guid teamId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                IConfiguration configuration,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                        await access.GetMemberTeamAsync(userId, teamId, cancellationToken) is null)
                {
                    return TypedResults.NotFound();
                }

                var apiBase = configuration["Hooks:ApiUrl"] ?? "http://localhost:5009";
                var hooks = await dbContext.Hooks.AsNoTracking()
                    .Where(hook => hook.TeamId == teamId)
                    .OrderBy(hook => hook.CreatedAt)
                    .Select(hook => new ManagedHookResponse(
                        hook.Id,
                        hook.Slug,
                        $"{apiBase.TrimEnd('/')}/catch/{hook.Slug}",
                        hook.CreatedAt))
                    .ToArrayAsync(cancellationToken);
                return TypedResults.Ok<IReadOnlyList<ManagedHookResponse>>(hooks);
            })
            .WithName("GetManagedHooks")
            .WithSummary("List permanent hooks for a team");

        proHooks.MapPost("/", async Task<Results<Created<ManagedHookResponse>, NotFound, Conflict<string>, StatusCodeHttpResult>> (
                Guid teamId,
                CreateManagedHookRequest request,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                IConfiguration configuration,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                    await access.GetAdministratorTeamAsync(userId, teamId, cancellationToken) is null)
                {
                    return TypedResults.NotFound();
                }

                if (!await access.HasActiveProAsync(teamId, cancellationToken))
                {
                    return TypedResults.StatusCode(StatusCodes.Status402PaymentRequired);
                }

                var slug = request.Slug.Trim();
                if (await dbContext.Hooks.AnyAsync(hook => hook.Slug == slug, cancellationToken))
                {
                    return TypedResults.Conflict("That custom hook URL is already in use.");
                }

                var hook = new ManagedHook
                {
                    Id = Guid.NewGuid(),
                    TeamId = teamId,
                    CreatedByUserId = userId,
                    Slug = slug,
                    CreatedAt = timeProvider.GetUtcNow()
                };
                dbContext.Hooks.Add(hook);
                await dbContext.SaveChangesAsync(cancellationToken);

                var apiBase = configuration["Hooks:ApiUrl"] ?? "http://localhost:5009";
                var response = new ManagedHookResponse(
                    hook.Id, hook.Slug, $"{apiBase.TrimEnd('/')}/catch/{hook.Slug}", hook.CreatedAt);
                return TypedResults.Created($"/api/pro/hooks/{hook.Id}", response);
            })
            .RequireRateLimiting("write")
            .WithName("CreateManagedHook")
            .WithSummary("Create a permanent custom webhook URL")
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status402PaymentRequired);

        proHooks.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound>> (
                Guid id,
                Guid teamId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                    await access.GetAdministratorTeamAsync(userId, teamId, cancellationToken) is null)
                {
                    return TypedResults.NotFound();
                }

                var hook = await dbContext.Hooks
                    .SingleOrDefaultAsync(item => item.Id == id && item.TeamId == teamId, cancellationToken);
                if (hook is null)
                {
                    return TypedResults.NotFound();
                }

                dbContext.Hooks.Remove(hook);
                await dbContext.SaveChangesAsync(cancellationToken);
                return TypedResults.NoContent();
            })
            .RequireRateLimiting("write")
            .WithName("DeleteManagedHook")
            .WithSummary("Delete a permanent hook and its history");

        MapBillingEndpoints(app);
        return app;
    }

    private static async Task<IResult> CaptureAsync(
        string hookId,
        HttpRequest request,
        IWebhookCaptureService captureService,
        IHubContext<WebhookHub> hub,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(hookId) || hookId.Length > 128)
        {
            return TypedResults.BadRequest(new { error = "Invalid hook ID." });
        }

        if (request.ContentLength > MaximumBodyBytes)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var body = await LimitedRequestBodyReader.ReadAsync(request.Body, MaximumBodyBytes, cancellationToken);
        if (body is null)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var headers = request.Headers
            .Where(pair => !IsSensitiveHeader(pair.Key))
            .ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Select(value => value ?? string.Empty).ToArray(),
                StringComparer.OrdinalIgnoreCase);
        var webhookEvent = new WebhookEvent(
            Guid.NewGuid(),
            hookId,
            request.Method,
            request.Path.Value ?? "/",
            request.QueryString.Value ?? string.Empty,
            headers,
            request.ContentType ?? string.Empty,
            Encoding.UTF8.GetString(body),
            Convert.ToBase64String(body),
            request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            timeProvider.GetUtcNow());

        await captureService.CaptureAsync(webhookEvent, cancellationToken);
        await hub.Clients.Group(hookId).SendAsync("ReceiveWebhook", webhookEvent, cancellationToken);
        return TypedResults.Ok(new { received = true, id = webhookEvent.Id, receivedAt = webhookEvent.ReceivedAt });
    }

    public static bool IsSensitiveHeader(string name)
    {
        var normalized = name.Trim().ToLowerInvariant();
        return normalized is "authorization" or "proxy-authorization" or "cookie" or "set-cookie" ||
               normalized.Contains("signature", StringComparison.Ordinal);
    }

    private static async Task<IResult> GetEventsAsync(
        string hookId,
        ClaimsPrincipal principal,
        HooksDbContext dbContext,
        HookAccessService access,
        IWebhookCaptureService captureService,
        int skip = 0,
        int take = 50,
        DateTimeOffset? before = null,
        CancellationToken cancellationToken = default)
    {
        if (skip < 0 || take is < 1 or > 500)
        {
            return TypedResults.BadRequest(new { error = "Use skip >= 0 and take between 1 and 500." });
        }

        var managedHook = await dbContext.Hooks.AsNoTracking()
            .SingleOrDefaultAsync(hook => hook.Slug == hookId, cancellationToken);
        if (managedHook is not null)
        {
            if (!TryGetUserId(principal, out var userId) ||
                await access.GetMemberTeamAsync(userId, managedHook.TeamId, cancellationToken) is null ||
                !await access.HasActiveProAsync(managedHook.TeamId, cancellationToken))
            {
                return TypedResults.NotFound();
            }
        }

        return TypedResults.Ok(await captureService.GetEventsAsync(hookId, skip, take, before, cancellationToken));
    }

    private static async Task<IResult> ClearEventsAsync(
        string hookId,
        ClaimsPrincipal principal,
        HooksDbContext dbContext,
        HookAccessService access,
        IWebhookCaptureService captureService,
        CancellationToken cancellationToken)
    {
        var managedHook = await dbContext.Hooks.AsNoTracking()
            .SingleOrDefaultAsync(hook => hook.Slug == hookId, cancellationToken);
        if (managedHook is not null &&
            (!TryGetUserId(principal, out var userId) ||
             await access.GetAdministratorTeamAsync(userId, managedHook.TeamId, cancellationToken) is null))
        {
            return TypedResults.NotFound();
        }

        await captureService.ClearAsync(hookId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static void MapBillingEndpoints(WebApplication app)
    {
        app.MapGet("/api/hooks/launch-status", (HookAccessService access) =>
                TypedResults.Ok(new { freeLaunchEnabled = access.FreeLaunchEnabled }))
            .AllowAnonymous()
            .WithTags("Hooks Billing")
            .WithName("GetHooksLaunchStatus")
            .WithSummary("Get whether Hooks features are free during the launch offer");

        var billing = app.MapGroup("/api/hooks/billing").RequireAuthorization().WithTags("Hooks Billing");

        billing.MapGet("/subscription", async Task<Results<Ok<HookSubscriptionStatusResponse>, NotFound>> (
                Guid teamId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                        await access.GetMemberTeamAsync(userId, teamId, cancellationToken) is null)
                {
                    return TypedResults.NotFound();
                }

                var subscription = await dbContext.Subscriptions.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.TeamId == teamId, cancellationToken);
                var proEnabled = await access.HasActiveProAsync(teamId, cancellationToken);
                return TypedResults.Ok(new HookSubscriptionStatusResponse(
                    subscription?.Status ?? "free",
                    proEnabled,
                    subscription?.CurrentPeriodEndsAt,
                    access.FreeLaunchEnabled));
            })
            .WithName("GetHookSubscription")
            .WithSummary("Get a team's current Pro subscription status");

        billing.MapPost("/subscription", async Task<IResult> (
                Guid teamId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                RazorpayBillingService razorpay,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                        await access.GetAdministratorTeamAsync(userId, teamId, cancellationToken) is null)
                {
                    return TypedResults.NotFound();
                }

                if (access.FreeLaunchEnabled)
                {
                    return TypedResults.Conflict(new
                    {
                        error = "Checkout is disabled while Hooks features are free during launch."
                    });
                }

                var existing = await dbContext.Subscriptions
                    .SingleOrDefaultAsync(subscription => subscription.TeamId == teamId, cancellationToken);
                if (existing is not null && existing.Status is "created" or "active")
                {
                    return TypedResults.Conflict(new { error = "This team already has a current subscription." });
                }

                if (!razorpay.IsConfigured)
                {
                    return TypedResults.Problem(
                        "Razorpay billing is not configured.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }

                var created = await razorpay.CreateSubscriptionAsync(teamId, cancellationToken);
                if (existing is null)
                {
                    dbContext.Subscriptions.Add(new HookSubscription
                    {
                        Id = Guid.NewGuid(),
                        TeamId = teamId,
                        ProviderSubscriptionId = created.SubscriptionId,
                        Status = created.Status,
                        UpdatedAt = timeProvider.GetUtcNow()
                    });
                }
                else
                {
                    existing.ProviderSubscriptionId = created.SubscriptionId;
                    existing.Status = created.Status;
                    existing.UpdatedAt = timeProvider.GetUtcNow();
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                return TypedResults.Ok(created);
            })
            .RequireRateLimiting("write")
            .WithName("CreateHookSubscription")
            .WithSummary("Start a Razorpay Pro subscription");

        billing.MapPost("/subscription/cancel", async Task<IResult> (
                Guid teamId,
                ClaimsPrincipal principal,
                HooksDbContext dbContext,
                HookAccessService access,
                RazorpayBillingService razorpay,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetUserId(principal, out var userId) ||
                        await access.GetAdministratorTeamAsync(userId, teamId, cancellationToken) is null)
                {
                    return TypedResults.NotFound();
                }

                var subscription = await dbContext.Subscriptions
                    .SingleOrDefaultAsync(item => item.TeamId == teamId, cancellationToken);
                if (subscription is null || subscription.Status is "cancelled" or "completed" or "cancel_at_cycle_end")
                {
                    return TypedResults.NotFound();
                }

                if (!razorpay.IsConfigured)
                {
                    return TypedResults.Problem(
                        "Razorpay billing is not configured.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }

                await razorpay.CancelSubscriptionAsync(subscription.ProviderSubscriptionId, cancellationToken);
                subscription.Status = "cancel_at_cycle_end";
                subscription.UpdatedAt = timeProvider.GetUtcNow();
                await dbContext.SaveChangesAsync(cancellationToken);
                return TypedResults.NoContent();
            })
            .RequireRateLimiting("write")
            .WithName("CancelHookSubscription")
            .WithSummary("Cancel the team’s Razorpay subscription at the end of its billing cycle");

        app.MapPost("/api/hooks/billing/razorpay-webhook", HandleRazorpayWebhookAsync)
            .AllowAnonymous()
            .WithTags("Hooks Billing")
            .WithName("HandleRazorpayWebhook")
            .WithSummary("Process verified Razorpay subscription events")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> HandleRazorpayWebhookAsync(
        HttpRequest request,
        HooksDbContext dbContext,
        RazorpayBillingService razorpay,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaximumBodyBytes)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var rawBytes = await LimitedRequestBodyReader.ReadAsync(
            request.Body,
            MaximumBodyBytes,
            cancellationToken);
        if (rawBytes is null)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }
        var rawBody = Encoding.UTF8.GetString(rawBytes);

        if (!razorpay.VerifyWebhookSignature(rawBody, request.Headers["X-Razorpay-Signature"].ToString()))
        {
            return TypedResults.Unauthorized();
        }

        using var document = JsonDocument.Parse(rawBody);
        var root = document.RootElement;
        var eventName = root.TryGetProperty("event", out var name) ? name.GetString() : null;
        if (eventName is null ||
            !root.TryGetProperty("payload", out var payload) ||
            !payload.TryGetProperty("subscription", out var subscriptionPayload) ||
            !subscriptionPayload.TryGetProperty("entity", out var entity) ||
            !entity.TryGetProperty("id", out var idProperty))
        {
            return TypedResults.BadRequest(new { error = "Invalid Razorpay subscription event." });
        }

        var subscriptionId = idProperty.GetString();
        if (string.IsNullOrWhiteSpace(subscriptionId))
        {
            return TypedResults.BadRequest(new { error = "Missing subscription ID." });
        }

        var providerEventId = root.TryGetProperty("id", out var eventIdProperty)
            ? eventIdProperty.GetString()
            : Convert.ToHexString(SHA256.HashData(rawBytes));
        if (string.IsNullOrWhiteSpace(providerEventId))
        {
            providerEventId = Convert.ToHexString(SHA256.HashData(rawBytes));
        }
        if (await dbContext.BillingEvents.AsNoTracking()
                .AnyAsync(item => item.ProviderEventId == providerEventId, cancellationToken))
        {
            return TypedResults.Ok();
        }

        var subscription = await dbContext.Subscriptions
            .SingleOrDefaultAsync(item => item.ProviderSubscriptionId == subscriptionId, cancellationToken);
        if (subscription is null)
        {
            return TypedResults.Ok();
        }

        subscription.Status = eventName switch
        {
            "subscription.activated" or "subscription.charged" or "subscription.resumed" => "active",
            "subscription.cancelled" => "cancelled",
            "subscription.paused" => "paused",
            "subscription.halted" => "halted",
            "subscription.completed" => "completed",
            "subscription.pending" => "pending",
            _ => subscription.Status
        };
        if (entity.TryGetProperty("current_end", out var currentEnd) &&
            currentEnd.TryGetInt64(out var unixSeconds))
        {
            subscription.CurrentPeriodEndsAt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        }
        subscription.UpdatedAt = timeProvider.GetUtcNow();
        dbContext.BillingEvents.Add(new HookBillingEvent
        {
            Id = Guid.NewGuid(),
            ProviderEventId = providerEventId,
            EventName = eventName,
            ProviderSubscriptionId = subscriptionId,
            ReceivedAt = timeProvider.GetUtcNow()
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok();
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
}
