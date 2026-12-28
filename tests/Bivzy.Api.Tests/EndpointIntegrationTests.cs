using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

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

    private static WebApplicationFactory<Program> CreateFactory()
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
                        ["DataProtection:KeysPath"] =
                            Path.Combine(dataDirectory, "keys")
                    });
                });
            });
    }

    private sealed class HookAuthResponseDto
    {
        public required string AccessToken { get; init; }
    }
}
