using DriverTime.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DriverTime.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261202120000_AddDeliveryEtaFields")]
public partial class AddDeliveryEtaFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "EstimatedArrivalAtUtc",
            table: "Deliveries",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "EtaLastCalculatedAtUtc",
            table: "Deliveries",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "EtaCalculationStartedAtUtc",
            table: "Deliveries",
            type: "timestamp with time zone",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EstimatedArrivalAtUtc",
            table: "Deliveries");

        migrationBuilder.DropColumn(
            name: "EtaLastCalculatedAtUtc",
            table: "Deliveries");

        migrationBuilder.DropColumn(
            name: "EtaCalculationStartedAtUtc",
            table: "Deliveries");
    }
}
