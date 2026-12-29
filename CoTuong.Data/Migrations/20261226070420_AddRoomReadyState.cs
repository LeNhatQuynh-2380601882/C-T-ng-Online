using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoTuong.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRoomReadyState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "GuestReady",
                table: "Rooms",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HostReady",
                table: "Rooms",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastActivityAt",
                table: "Rooms",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SYSDATETIMEOFFSET()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GuestReady",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "HostReady",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "LastActivityAt",
                table: "Rooms");
        }
    }
}
