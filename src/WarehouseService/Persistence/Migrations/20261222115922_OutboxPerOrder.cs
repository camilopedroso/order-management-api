using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderManagement.WarehouseService.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OutboxPerOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAt",
                schema: "Messaging",
                table: "OutboxMessages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrderId",
                schema: "Messaging",
                table: "OutboxMessages",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            // The rows saved before this column existed: their order is in
            // the message, which always has it.
            migrationBuilder.Sql(
                """
                UPDATE [Messaging].[OutboxMessages]
                SET [OrderId] = ISNULL(JSON_VALUE([Content], '$.orderId'), '');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_PendingByOrder",
                schema: "Messaging",
                table: "OutboxMessages",
                columns: new[] { "OrderId", "OccurredAt" },
                filter: "[ProcessedAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_PendingByOrder",
                schema: "Messaging",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                schema: "Messaging",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "OrderId",
                schema: "Messaging",
                table: "OutboxMessages");
        }
    }
}
