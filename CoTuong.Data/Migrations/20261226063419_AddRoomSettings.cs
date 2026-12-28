using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoTuong.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRoomSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowChat",
                table: "Rooms",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowVideoChat",
                table: "Rooms",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ColorMode",
                table: "Rooms",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "RANDOM");

            migrationBuilder.AddColumn<bool>(
                name: "IsPrivate",
                table: "Rooms",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Rooms",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PasswordHash",
                table: "Rooms",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TimeControlMinutes",
                table: "Rooms",
                type: "int",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_ColorMode",
                table: "Rooms",
                sql: "[ColorMode] IN ('RED','BLACK','RANDOM')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_ColorMode",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "AllowChat",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "AllowVideoChat",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "ColorMode",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "IsPrivate",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "PasswordHash",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "TimeControlMinutes",
                table: "Rooms");
        }
    }
}
