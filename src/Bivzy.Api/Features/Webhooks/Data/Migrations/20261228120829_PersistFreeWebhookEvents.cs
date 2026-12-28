using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bivzy.Api.Features.Webhooks.Data.Migrations;

/// <inheritdoc />
public partial class _20261228120829_PersistFreeWebhookEvents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FreeEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                HookId = table.Column<string>(type: "text", nullable: false),
                ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Method = table.Column<string>(type: "text", nullable: false),
                Path = table.Column<string>(type: "text", nullable: false),
                QueryString = table.Column<string>(type: "text", nullable: false),
                HeadersJson = table.Column<string>(type: "text", nullable: false),
                ContentType = table.Column<string>(type: "text", nullable: false),
                Body = table.Column<byte[]>(type: "bytea", nullable: false),
                RemoteIpAddress = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FreeEvents", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FreeEvents_HookId_ReceivedAt",
            table: "FreeEvents",
            columns: new[] { "HookId", "ReceivedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FreeEvents");
    }
}
