using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restoran.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class KitchenSentQuantity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SentQuantity",
                table: "OrderItem",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            // Bu sürümden önceki kalemler mutfağa gönderilmiş sayılır; eski adisyonlar "gönderilmedi" görünmesin.
            migrationBuilder.Sql("UPDATE \"OrderItem\" SET \"SentQuantity\" = CASE WHEN \"IsCancelled\" THEN 0 ELSE \"Quantity\" END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SentQuantity",
                table: "OrderItem");
        }
    }
}
