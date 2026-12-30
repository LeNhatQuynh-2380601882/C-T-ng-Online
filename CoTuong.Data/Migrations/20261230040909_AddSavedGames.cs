using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoTuong.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSavedGames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SavedGames",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Fen = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    InitialFen = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    MovesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RedTimeRemainingMs = table.Column<int>(type: "int", nullable: true),
                    BlackTimeRemainingMs = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "SAVED"),
                    Result = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedGames", x => x.Id);
                    table.CheckConstraint("CK_SavedGames_Result", "[Result] IS NULL OR [Result] IN ('WIN','LOSS','DRAW')");
                    table.CheckConstraint("CK_SavedGames_Status", "[Status] IN ('SAVED','COMPLETED')");
                    table.ForeignKey(
                        name: "FK_SavedGames_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SavedGames_Status",
                table: "SavedGames",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_SavedGames_UserId",
                table: "SavedGames",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SavedGames");
        }
    }
}
