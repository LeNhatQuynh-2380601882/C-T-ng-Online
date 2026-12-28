using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoTuong.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRoomFullFinishedAndInviteStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invites_Status",
                table: "RoomInvites");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms",
                sql: "[Status] IN ('WAITING','FULL','PLAYING','FINISHED','CLOSED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invites_Status",
                table: "RoomInvites",
                sql: "[Status] IN ('PENDING','ACCEPTED','DECLINED','EXPIRED','CANCELLED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invites_Status",
                table: "RoomInvites");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms",
                sql: "[Status] IN ('WAITING','PLAYING','CLOSED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invites_Status",
                table: "RoomInvites",
                sql: "[Status] IN ('PENDING','ACCEPTED','DECLINED')");
        }
    }
}
