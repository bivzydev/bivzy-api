using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bivzy.Api.Features.Invoices.Data.Migrations;

/// <inheritdoc />
public partial class _20261216103207_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Invoices",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                InvoiceNumber = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                InvoiceDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                SellerName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                SellerGstin = table.Column<string>(type: "TEXT", maxLength: 15, nullable: true),
                SellerAddress = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                SellerState = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                BuyerName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                BuyerGstin = table.Column<string>(type: "TEXT", maxLength: 15, nullable: true),
                BuyerAddress = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                BuyerState = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Notes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invoices", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "InvoiceItems",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                InvoiceId = table.Column<Guid>(type: "TEXT", nullable: false),
                LineNumber = table.Column<int>(type: "INTEGER", nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Hsn = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                Quantity = table.Column<decimal>(type: "TEXT", nullable: false),
                Rate = table.Column<decimal>(type: "TEXT", nullable: false),
                GstRate = table.Column<decimal>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InvoiceItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_InvoiceItems_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InvoiceItems_InvoiceId",
            table: "InvoiceItems",
            column: "InvoiceId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "InvoiceItems");

        migrationBuilder.DropTable(
            name: "Invoices");
    }
}
