using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restoran.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ItemSettledQuantity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SettledQuantity",
                table: "OrderItem",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SettledQuantity",
                table: "OrderItem");
        }
    }
}
