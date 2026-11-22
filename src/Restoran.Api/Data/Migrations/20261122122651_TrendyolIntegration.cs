using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restoran.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class TrendyolIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExternalOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    PackageId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    OrderNumber = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    OrderCode = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ExternalTotal = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    CustomerName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CustomerPhone = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Address = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CustomerNote = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    PaymentType = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    PaymentDetail = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    IsPrepaid = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsStorePickup = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsOwnCourier = table.Column<bool>(type: "INTEGER", nullable: false),
                    PreparationMinutes = table.Column<int>(type: "INTEGER", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AcceptedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    PartialCancel = table.Column<bool>(type: "INTEGER", nullable: false),
                    ItemIdsJson = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    RawJson = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExternalOrders_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrendyolProductMaps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    TrendyolProductId = table.Column<long>(type: "INTEGER", nullable: false),
                    TrendyolName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrendyolProductMaps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrendyolProductMaps_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalOrders_OrderId",
                table: "ExternalOrders",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalOrders_Source_PackageId",
                table: "ExternalOrders",
                columns: new[] { "Source", "PackageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrendyolProductMaps_ProductId",
                table: "TrendyolProductMaps",
                column: "ProductId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExternalOrders");

            migrationBuilder.DropTable(
                name: "TrendyolProductMaps");
        }
    }
}
