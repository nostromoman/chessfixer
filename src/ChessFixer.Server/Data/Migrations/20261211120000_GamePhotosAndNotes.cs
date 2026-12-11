using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChessFixer.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class GamePhotosAndNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PhoneToken",
                table: "Games",
                type: "TEXT",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            // The existing games get their random key too (128 bits, as Game.NewPhoneToken), before the unique index.
            migrationBuilder.Sql("UPDATE \"Games\" SET \"PhoneToken\" = lower(hex(randomblob(16)));");

            migrationBuilder.CreateTable(
                name: "GameNotes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GameId = table.Column<int>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Author = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ViaPhone = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GameNotes_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GamePhotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GameId = table.Column<int>(type: "INTEGER", nullable: false),
                    Data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Thumbnail = table.Column<byte[]>(type: "BLOB", nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UploadedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ViaPhone = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GamePhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GamePhotos_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Games_PhoneToken",
                table: "Games",
                column: "PhoneToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GameNotes_GameId",
                table: "GameNotes",
                column: "GameId");

            migrationBuilder.CreateIndex(
                name: "IX_GamePhotos_GameId",
                table: "GamePhotos",
                column: "GameId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "GameNotes");

            migrationBuilder.DropTable(name: "GamePhotos");

            migrationBuilder.DropIndex(name: "IX_Games_PhoneToken", table: "Games");

            migrationBuilder.DropColumn(name: "PhoneToken", table: "Games");
        }
    }
}
