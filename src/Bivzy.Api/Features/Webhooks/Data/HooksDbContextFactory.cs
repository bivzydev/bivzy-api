using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Bivzy.Api.Features.Webhooks.Data;

public sealed class HooksDbContextFactory : IDesignTimeDbContextFactory<HooksDbContext>
{
    public HooksDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Hooks")
            ?? "Server=tcp:localhost,1433;Initial Catalog=Hooks;User ID=design;Password=design;Encrypt=True;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<HooksDbContext>()
            .UseAzureSql(connectionString)
            .Options;

        return new HooksDbContext(options);
    }
}
