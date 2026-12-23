using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomemadeFood.Api.Migrations
{
    /// <inheritdoc />
    public partial class RemoveLegacyProducerCapacityColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CapacityDate",
                table: "ProducerProfiles");

            migrationBuilder.DropColumn(
                name: "DailyCapacity",
                table: "ProducerProfiles");

            migrationBuilder.DropColumn(
                name: "RemainingCapacity",
                table: "ProducerProfiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "CapacityDate",
                table: "ProducerProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DailyCapacity",
                table: "ProducerProfiles",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RemainingCapacity",
                table: "ProducerProfiles",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }
    }
}
