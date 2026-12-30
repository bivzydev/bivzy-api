using Bivzy.Api.Features.Webhooks.Models;
using Bivzy.Api.Features.Webhooks.Services;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Bivzy.Api.Features.Webhooks.Contracts;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Endpoints;
using Bivzy.Api.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Tests;

public class WebhookStoreTests
{
    [Fact]
    public void SensitiveWebhookHeadersAreExcluded()
    {
        Assert.True(WebhookEndpoints.IsSensitiveHeader("Authorization"));
        Assert.True(WebhookEndpoints.IsSensitiveHeader("X-Signature"));
        Assert.True(WebhookEndpoints.IsSensitiveHeader("Cookie"));
        Assert.False(WebhookEndpoints.IsSensitiveHeader("Content-Type"));
    }

    [Fact]
    public async Task ProductionFreeLaunchDoesNotRequireRazorpaySecretsAtStartup()
    {
        await using var app = CreateOptionsValidationApp(freeLaunchEnabled: true);

        await app.StartAsync();
        await app.StopAsync();
    }

    [Fact]
    public async Task ProductionPaidModeRequiresRazorpaySecretsAtStartup()
    {
        await using var app = CreateOptionsValidationApp(freeLaunchEnabled: false);

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => app.StartAsync());
    }

    [Fact]
    public void RegistrationValidationReturnsClearPasswordMessages()
    {
        var shortPassword = CreateRegistrationRequest("abc12");
        var weakPassword = CreateRegistrationRequest("abcdefghijkl");

        var shortErrors = Validate(shortPassword);
        var weakErrors = Validate(weakPassword);

        Assert.Contains(shortErrors, error =>
            error.ErrorMessage == "Password must be at least 12 characters long.");
        Assert.Contains(weakErrors, error =>
            error.ErrorMessage ==
            "Password must include uppercase and lowercase letters, a number, and a special character.");
    }

    [Fact]
    public void StoreCapsEventsAtFiftyPerHook()
    {
        var store = new WebhookStore();

        for (var index = 0; index < 55; index++)
        {
            store.Add(CreateEvent(index));
        }

        Assert.Equal(50, store.Get("hook-a").Count);
        Assert.Equal("event-54", store.Get("hook-a")[0].Body);
        Assert.Equal("event-5", store.Get("hook-a")[49].Body);
    }

    [Fact]
    public void ClearRemovesOnlyTheRequestedHook()
    {
        var store = new WebhookStore();
        store.Add(CreateEvent(1));
        store.Add(CreateEvent(2, "hook-b"));

        store.Clear("hook-a");

        Assert.Empty(store.Get("hook-a"));
        Assert.Single(store.Get("hook-b"));
    }

    [Fact]
    public void RemoveExpiredEvictsInactiveHooksButKeepsRecentOnes()
    {
        var store = new WebhookStore();
        var now = DateTimeOffset.UtcNow;
        store.Add(CreateEvent(1, "old", now.AddHours(-25)));
        store.Add(CreateEvent(2, "recent", now.AddHours(-23)));

        Assert.Equal(1, store.RemoveExpired(now.AddHours(-24)));
        Assert.Empty(store.Get("old"));
        Assert.Single(store.Get("recent"));
    }

    [Fact]
    public void ConcurrentWritesStillRespectFiftyEventLimit()
    {
        var store = new WebhookStore();
        Parallel.For(0, 500, index => store.Add(CreateEvent(index)));

        Assert.Equal(50, store.Get("hook-a").Count);
    }

    [Fact]
    public async Task RequestBodyReaderAcceptsLimitAndRejectsOneByteOver()
    {
        var exactLimit = await LimitedRequestBodyReader.ReadAsync(new MemoryStream([1, 2, 3]), 3, default);
        var overLimit = await LimitedRequestBodyReader.ReadAsync(new MemoryStream([1, 2, 3, 4]), 3, default);

        Assert.Equal(new byte[] { 1, 2, 3 }, exactLimit);
        Assert.Null(overLimit);
    }

    [Fact]
    public async Task RegistrationCreatesTeamAndStoresOnlyTokenHash()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<HooksDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new HooksDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var service = new HookAuthenticationService(
            dbContext,
            new PasswordHasher<HookUser>(),
            TimeProvider.System);

        var result = await service.RegisterAsync(new RegisterHookUserRequest
        {
            Email = "dev@example.com",
            Password = "a-long-test-password",
            DisplayName = "Dev",
            TeamName = "Example"
        }, default);

        Assert.NotNull(result);
        Assert.Equal("Owner", result.Role);
        Assert.NotEqual(result.AccessToken, await dbContext.Sessions.Select(item => item.TokenHash).SingleAsync());
        Assert.Equal(1, await dbContext.TeamMembers.CountAsync());
        var signedIn = await service.SignInAsync(new SignInHookUserRequest
        {
            Email = "DEV@example.com",
            Password = "a-long-test-password"
        }, default);
        Assert.NotNull(signedIn);
        Assert.Equal(result.UserId, signedIn.UserId);
        Assert.Null(await service.RegisterAsync(new RegisterHookUserRequest
        {
            Email = "DEV@example.com",
            Password = "a-long-test-password",
            DisplayName = "Dev",
            TeamName = "Duplicate"
        }, default));
    }

    [Fact]
    public async Task ManagedHookEventsPersistAndExpireAfterThirtyDays()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<HooksDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new HooksDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var team = new HookTeam
        {
            Id = Guid.NewGuid(),
            Name = "Pro team",
            OwnerUserId = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        var hook = new ManagedHook
        {
            Id = Guid.NewGuid(),
            TeamId = team.Id,
            CreatedByUserId = team.OwnerUserId,
            Slug = "permanent-hook",
            CreatedAt = DateTimeOffset.UtcNow
        };
        dbContext.Teams.Add(team);
        dbContext.Hooks.Add(hook);
        await dbContext.SaveChangesAsync();

        var freeStore = new WebhookStore();
        var service = new WebhookCaptureService(dbContext, freeStore);
        var eventTime = DateTimeOffset.UtcNow.AddDays(-31);
        var webhookEvent = CreateEvent(1, "permanent-hook", eventTime);
        await service.CaptureAsync(webhookEvent, default);

        var events = await service.GetEventsAsync("permanent-hook", 0, 50, null, default);
        Assert.Single(events);
        Assert.Equal(webhookEvent.BodyBase64, events[0].BodyBase64);
        Assert.Empty(freeStore.Get("permanent-hook"));
        Assert.Equal(1, await service.RemoveExpiredPersistentEventsAsync(DateTimeOffset.UtcNow.AddDays(-30), default));
        Assert.Empty(await service.GetEventsAsync("permanent-hook", 0, 50, null, default));
    }

    [Fact]
    public async Task FreeHookEventsPersistInTheDatabaseAndRespectTheLimit()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<HooksDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new HooksDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var service = new WebhookCaptureService(dbContext, new WebhookStore());

        for (var index = 0; index < 55; index++)
        {
            await service.CaptureAsync(CreateEvent(index), default);
        }

        var events = await service.GetEventsAsync("hook-a", 0, 50, null, default);
        Assert.Equal(50, events.Count);
        Assert.Equal("event-54", events[0].Body);
        Assert.Equal("event-5", events[49].Body);
        Assert.Equal(50, await dbContext.FreeEvents.CountAsync());
    }

    [Fact]
    public async Task FreeHookEventsExpireAfterTwentyFourHours()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<HooksDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new HooksDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var service = new WebhookCaptureService(dbContext, new WebhookStore());
        var now = DateTimeOffset.UtcNow;

        await service.CaptureAsync(CreateEvent(1, "old", now.AddHours(-25)), default);
        await service.CaptureAsync(CreateEvent(2, "recent", now.AddHours(-23)), default);

        Assert.Equal(1, await service.RemoveExpiredFreeHooksAsync(now.AddHours(-24), default));
        Assert.Empty(await service.GetEventsAsync("old", 0, 50, null, default));
        Assert.Single(await service.GetEventsAsync("recent", 0, 50, null, default));
    }

    [Fact]
    public async Task AdministratorAccessRequiresOwnerOrAdminRole()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<HooksDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new HooksDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var team = new HookTeam
        {
            Id = Guid.NewGuid(),
            Name = "Team",
            OwnerUserId = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        dbContext.Teams.Add(team);
        dbContext.Users.AddRange(
            new HookUser
            {
                Id = ownerId,
                Email = "owner@example.com",
                NormalizedEmail = "OWNER@EXAMPLE.COM",
                DisplayName = "Owner",
                PasswordHash = "test",
                CreatedAt = DateTimeOffset.UtcNow
            },
            new HookUser
            {
                Id = memberId,
                Email = "member@example.com",
                NormalizedEmail = "MEMBER@EXAMPLE.COM",
                DisplayName = "Member",
                PasswordHash = "test",
                CreatedAt = DateTimeOffset.UtcNow
            });
        dbContext.TeamMembers.AddRange(
            new HookTeamMember { TeamId = team.Id, UserId = ownerId, Role = "Owner", JoinedAt = DateTimeOffset.UtcNow },
            new HookTeamMember { TeamId = team.Id, UserId = memberId, Role = "Member", JoinedAt = DateTimeOffset.UtcNow });
        await dbContext.SaveChangesAsync();
        var access = new HookAccessService(
            dbContext,
            TimeProvider.System,
            PaidModeConfiguration());

        Assert.NotNull(await access.GetAdministratorTeamAsync(ownerId, team.Id, default));
        Assert.Null(await access.GetAdministratorTeamAsync(memberId, team.Id, default));
    }

    [Fact]
    public async Task ProAccessRequiresAnActiveOrUnexpiredSubscription()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<HooksDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new HooksDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var teamId = Guid.NewGuid();
        dbContext.Teams.Add(new HookTeam
        {
            Id = teamId,
            Name = "Pro team",
            OwnerUserId = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        dbContext.Subscriptions.Add(new HookSubscription
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            ProviderSubscriptionId = "sub_123",
            Status = "cancelled",
            CurrentPeriodEndsAt = DateTimeOffset.UtcNow.AddDays(1),
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var access = new HookAccessService(
            dbContext,
            TimeProvider.System,
            PaidModeConfiguration());

        Assert.True(await access.HasActiveProAsync(teamId, default));
        var subscription = await dbContext.Subscriptions.SingleAsync();
        subscription.CurrentPeriodEndsAt = DateTimeOffset.UtcNow.AddDays(-1);
        await dbContext.SaveChangesAsync();
        Assert.False(await access.HasActiveProAsync(teamId, default));
    }

    [Fact]
    public async Task BillingEventIdsAreUniqueAndPersisted()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<HooksDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new HooksDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        dbContext.BillingEvents.Add(new HookBillingEvent
        {
            Id = Guid.NewGuid(),
            ProviderEventId = "evt_123",
            EventName = "subscription.activated",
            ProviderSubscriptionId = "sub_123",
            ReceivedAt = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();

        dbContext.BillingEvents.Add(new HookBillingEvent
        {
            Id = Guid.NewGuid(),
            ProviderEventId = "evt_123",
            EventName = "subscription.activated",
            ProviderSubscriptionId = "sub_123",
            ReceivedAt = DateTimeOffset.UtcNow
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public void RazorpaySignatureVerifierAcceptsOnlyValidHmac()
    {
        const string body = "{\"event\":\"subscription.activated\"}";
        const string secret = "test-secret";
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
        var service = new RazorpayBillingService(
            new TestHttpClientFactory(),
            Options.Create(new RazorpayOptions { WebhookSecret = secret }));

        Assert.True(service.VerifyWebhookSignature(body, signature));
        Assert.False(service.VerifyWebhookSignature(body, "00"));
    }

    private static WebhookEvent CreateEvent(
        int index,
        string hookId = "hook-a",
        DateTimeOffset? receivedAt = null) =>
        new(
            Guid.NewGuid(),
            hookId,
            "POST",
            "/",
            string.Empty,
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase),
            "application/json",
            $"event-{index}",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"event-{index}")),
            "127.0.0.1",
            receivedAt ?? DateTimeOffset.UtcNow);

    private static RegisterHookUserRequest CreateRegistrationRequest(string password) =>
        new()
        {
            Email = "dev@example.com",
            Password = password,
            DisplayName = "Dev",
            TeamName = "Example"
        };

    private static IConfiguration PaidModeConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Hooks:FreeLaunchEnabled"] = "false"
            })
            .Build();

    private static WebApplication CreateOptionsValidationApp(bool freeLaunchEnabled)
    {
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "bivzy-options-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDirectory);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [],
            EnvironmentName = "Production",
            ContentRootPath = dataDirectory
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Invoices"] =
                "Data Source=" + Path.Combine(dataDirectory, "invoice.db"),
            ["ConnectionStrings:Hooks"] =
                "Host=localhost;Database=hooks;Username=test;Password=test",
            ["DataProtection:KeysPath"] = Path.Combine(dataDirectory, "keys"),
            ["Hooks:FreeLaunchEnabled"] = freeLaunchEnabled ? "true" : "false",
            ["Razorpay:KeyId"] = string.Empty,
            ["Razorpay:KeySecret"] = string.Empty,
            ["Razorpay:PlanId"] = string.Empty,
            ["Razorpay:WebhookSecret"] = string.Empty
        });
        builder.AddBivzyInfrastructure();
        return builder.Build();
    }

    private static List<ValidationResult> Validate(RegisterHookUserRequest request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, true);
        return results;
    }

    private sealed class TestHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
