using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bivzy.Api.Features.Webhooks.Data.Migrations;

/// <inheritdoc />
public partial class _20261228143511_AddHookBillingIdempotency : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BillingEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ProviderEventId = table.Column<string>(type: "text", nullable: false),
                EventName = table.Column<string>(type: "text", nullable: false),
                ProviderSubscriptionId = table.Column<string>(type: "text", nullable: false),
                ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BillingEvents", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Subscriptions_ProviderSubscriptionId",
            table: "Subscriptions",
            column: "ProviderSubscriptionId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BillingEvents_ProviderEventId",
            table: "BillingEvents",
            column: "ProviderEventId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BillingEvents");

        migrationBuilder.DropIndex(
            name: "IX_Subscriptions_ProviderSubscriptionId",
            table: "Subscriptions");
    }
}
