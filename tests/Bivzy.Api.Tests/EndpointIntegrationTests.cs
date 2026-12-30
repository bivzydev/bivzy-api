using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bivzy.Api.Tests;

public sealed class EndpointIntegrationTests
{
    [Fact]
    public async Task HealthEndpointsRespond()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var live = await client.GetAsync("/health/live");
        var ready = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task CaptureStoresEventAndFiltersSensitiveHeaders()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var hookId = "integration-" + Guid.NewGuid().ToString("N");

        using var capture = new HttpRequestMessage(HttpMethod.Post, "/catch/" + hookId + "?source=integration");
        capture.Content = JsonContent.Create(new { eventName = "captured", ok = true });
        capture.Headers.Add("Authorization", "Bearer test-secret");
        capture.Headers.Add("X-Signature", "test-signature");
        capture.Headers.Add("Cookie", "session=test-cookie");
        capture.Headers.Add("X-Debug-Source", "integration-test");

        var captureResponse = await client.SendAsync(capture);
        Assert.True(
            captureResponse.StatusCode == HttpStatusCode.OK,
            await captureResponse.Content.ReadAsStringAsync());

        var raw = await client.GetStringAsync("/api/hooks/" + hookId + "/events?take=50");
        using var document = JsonDocument.Parse(raw);
        Assert.Equal(1, document.RootElement.GetArrayLength());
        Assert.DoesNotContain("test-secret", raw);
        Assert.DoesNotContain("test-signature", raw);
        Assert.DoesNotContain("test-cookie", raw);
        Assert.Contains("integration-test", raw);
    }

    [Fact]
    public async Task UnauthorizedTeamOperationsAreNotFound()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var email = "owner-" + Guid.NewGuid().ToString("N") + "@example.com";
        var register = await client.PostAsJsonAsync("/api/hooks/auth/register", new
        {
            email,
            password = "StrongPassword123!",
            displayName = "Owner",
            teamName = "Integration Team"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var session = await register.Content.ReadFromJsonAsync<HookAuthResponseDto>();
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var response = await client.GetAsync("/api/pro/hooks?teamId=" + Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task TeamOwnerCanListMembersAndRevokePendingInvitations()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var register = await client.PostAsJsonAsync("/api/hooks/auth/register", new
        {
            email = "owner-" + Guid.NewGuid().ToString("N") + "@example.com",
            password = "StrongPassword123!",
            displayName = "Owner",
            teamName = "Integration Team"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var session = await register.Content.ReadFromJsonAsync<HookAuthResponseDto>();
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<HooksDbContext>();
            dbContext.Subscriptions.Add(new HookSubscription
            {
                Id = Guid.NewGuid(),
                TeamId = Guid.Parse(session.TeamId),
                ProviderSubscriptionId = "test-" + Guid.NewGuid().ToString("N"),
                Status = "active",
                UpdatedAt = DateTimeOffset.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }

        var members = await client.GetAsync($"/api/hooks/teams/{session.TeamId}/members");
        Assert.Equal(HttpStatusCode.OK, members.StatusCode);
        using (var memberDocument = JsonDocument.Parse(await members.Content.ReadAsStringAsync()))
        {
            Assert.Single(memberDocument.RootElement.EnumerateArray());
        }

        var create = await client.PostAsJsonAsync(
            $"/api/hooks/teams/{session.TeamId}/invitations",
            new { email = "teammate@example.com" });
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);

        var pending = await client.GetAsync($"/api/hooks/teams/{session.TeamId}/invitations");
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
        string invitationId;
        using (var invitationDocument = JsonDocument.Parse(await pending.Content.ReadAsStringAsync()))
        {
            invitationId = invitationDocument.RootElement[0].GetProperty("id").GetString()!;
        }

        var revoke = await client.DeleteAsync(
            $"/api/hooks/teams/{session.TeamId}/invitations/{invitationId}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        var afterRevoke = await client.GetFromJsonAsync<JsonElement[]>(
            $"/api/hooks/teams/{session.TeamId}/invitations");
        Assert.NotNull(afterRevoke);
        Assert.Empty(afterRevoke);
    }

    [Fact]
    public async Task FreeLaunchUnlocksProFeaturesAndPreventsNewCheckout()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var launchStatus = await client.GetFromJsonAsync<LaunchStatusDto>("/api/hooks/launch-status");
        Assert.NotNull(launchStatus);
        Assert.True(launchStatus.FreeLaunchEnabled);

        var register = await client.PostAsJsonAsync("/api/hooks/auth/register", new
        {
            email = "launch-" + Guid.NewGuid().ToString("N") + "@example.com",
            password = "StrongPassword123!",
            displayName = "Launch User",
            teamName = "Launch Team"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var session = await register.Content.ReadFromJsonAsync<HookAuthResponseDto>();
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var subscription = await client.GetFromJsonAsync<HookSubscriptionStatusDto>(
            $"/api/hooks/billing/subscription?teamId={session.TeamId}");
        Assert.NotNull(subscription);
        Assert.Equal("free", subscription.Status);
        Assert.True(subscription.ProEnabled);
        Assert.True(subscription.FreeLaunchEnabled);

        var hookSlug = "launch-" + Guid.NewGuid().ToString("N");
        var createHook = await client.PostAsJsonAsync(
            $"/api/pro/hooks?teamId={session.TeamId}",
            new { slug = hookSlug });
        Assert.True(
            createHook.StatusCode == HttpStatusCode.Created,
            await createHook.Content.ReadAsStringAsync());

        var createInvitation = await client.PostAsJsonAsync(
            $"/api/hooks/teams/{session.TeamId}/invitations",
            new { email = "launch-teammate@example.com" });
        Assert.Equal(HttpStatusCode.OK, createInvitation.StatusCode);

        var checkout = await client.PostAsJsonAsync(
            $"/api/hooks/billing/subscription?teamId={session.TeamId}",
            new { });
        Assert.Equal(HttpStatusCode.Conflict, checkout.StatusCode);
    }

    [Fact]
    public async Task FreeLaunchCanBeDisabledByConfiguration()
    {
        await using var factory = CreateFactory(freeLaunchEnabled: false);
        using var client = factory.CreateClient();
        var register = await client.PostAsJsonAsync("/api/hooks/auth/register", new
        {
            email = "paid-" + Guid.NewGuid().ToString("N") + "@example.com",
            password = "StrongPassword123!",
            displayName = "Paid User",
            teamName = "Paid Team"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var session = await register.Content.ReadFromJsonAsync<HookAuthResponseDto>();
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var launchStatus = await client.GetFromJsonAsync<LaunchStatusDto>("/api/hooks/launch-status");
        Assert.NotNull(launchStatus);
        Assert.False(launchStatus.FreeLaunchEnabled);

        var checkout = await client.PostAsJsonAsync(
            $"/api/hooks/billing/subscription?teamId={session.TeamId}",
            new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, checkout.StatusCode);
    }

    private static WebApplicationFactory<Program> CreateFactory(bool freeLaunchEnabled = true)
    {
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "bivzy-api-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDirectory);

        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, configuration) =>
                {
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Invoices"] =
                            "Data Source=" + Path.Combine(dataDirectory, "invoice.db"),
                        ["ConnectionStrings:Hooks"] =
                            "Data Source=" + Path.Combine(dataDirectory, "hooks.db"),
                        ["Hooks:FreeLaunchEnabled"] = freeLaunchEnabled ? "true" : "false",
                        ["DataProtection:KeysPath"] =
                            Path.Combine(dataDirectory, "keys")
                    });
                });
            });
    }

    private sealed class HookAuthResponseDto
    {
        public required string AccessToken { get; init; }
        public required string TeamId { get; init; }
    }

    private sealed class HookSubscriptionStatusDto
    {
        public required string Status { get; init; }
        public required bool ProEnabled { get; init; }
        public required bool FreeLaunchEnabled { get; init; }
    }

    private sealed class LaunchStatusDto
    {
        public required bool FreeLaunchEnabled { get; init; }
    }
}
