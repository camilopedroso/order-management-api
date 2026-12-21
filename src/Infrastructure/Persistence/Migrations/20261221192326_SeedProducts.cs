using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace OrderManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeedProducts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "Catalog",
                table: "Products",
                columns: new[] { "Id", "Name", "Price", "StockQuantity" },
                values: new object[,]
                {
                    { "PROD-001", "Wireless Mouse", 50.00m, 100 },
                    { "PROD-002", "USB-C Keyboard", 50.00m, 100 },
                    { "PROD-003", "27-inch Monitor", 1299.90m, 100 },
                    { "PROD-004", "Laptop Stand", 89.90m, 100 },
                    { "PROD-005", "Noise-Cancelling Headphones", 349.00m, 100 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "Catalog",
                table: "Products",
                keyColumn: "Id",
                keyValue: "PROD-001");

            migrationBuilder.DeleteData(
                schema: "Catalog",
                table: "Products",
                keyColumn: "Id",
                keyValue: "PROD-002");

            migrationBuilder.DeleteData(
                schema: "Catalog",
                table: "Products",
                keyColumn: "Id",
                keyValue: "PROD-003");

            migrationBuilder.DeleteData(
                schema: "Catalog",
                table: "Products",
                keyColumn: "Id",
                keyValue: "PROD-004");

            migrationBuilder.DeleteData(
                schema: "Catalog",
                table: "Products",
                keyColumn: "Id",
                keyValue: "PROD-005");
        }
    }
}
