namespace Bivzy.Api.Features.Webhooks.Services;

public static class HooksLaunchOptions
{
    public static bool IsFreeLaunchEnabled(IConfiguration configuration)
    {
        var value = configuration["Hooks:FreeLaunchEnabled"];
        return value is null || (bool.TryParse(value, out var enabled) && enabled);
    }
}
