using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriverTime.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverDeliveryWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_OrderId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_Deliveries_DriverId",
                table: "Deliveries");

            migrationBuilder.AddColumn<string>(
                name: "PreviousOrderStatus",
                table: "DeliveryOrders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_OrderId",
                table: "DeliveryOrders",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_DriverId_Open",
                table: "Deliveries",
                column: "DriverId",
                unique: true,
                filter: "\"Status\" IN ('Active', 'Delivered')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_OrderId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_Deliveries_DriverId_Open",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "PreviousOrderStatus",
                table: "DeliveryOrders");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_OrderId",
                table: "DeliveryOrders",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_DriverId",
                table: "Deliveries",
                column: "DriverId");
        }
    }
}
