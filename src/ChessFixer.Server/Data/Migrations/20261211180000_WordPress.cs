using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChessFixer.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class WordPress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WordPressAppPassword",
                table: "AppSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "WordPressUrl",
                table: "AppSettings",
                type: "TEXT",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "WordPressUserName",
                table: "AppSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            foreach (var table in new[] { "TournamentReports", "RoundReports" })
            {
                migrationBuilder.AddColumn<string>(
                    name: "WordPressEditUrl",
                    table: table,
                    type: "TEXT",
                    maxLength: 1000,
                    nullable: true);

                migrationBuilder.AddColumn<int>(
                    name: "WordPressPostId",
                    table: table,
                    type: "INTEGER",
                    nullable: true);

                migrationBuilder.AddColumn<DateTime>(
                    name: "WordPressSentAt",
                    table: table,
                    type: "TEXT",
                    nullable: true);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "TournamentReports", "RoundReports" })
            {
                migrationBuilder.DropColumn(name: "WordPressEditUrl", table: table);
                migrationBuilder.DropColumn(name: "WordPressPostId", table: table);
                migrationBuilder.DropColumn(name: "WordPressSentAt", table: table);
            }

            migrationBuilder.DropColumn(name: "WordPressAppPassword", table: "AppSettings");
            migrationBuilder.DropColumn(name: "WordPressUrl", table: "AppSettings");
            migrationBuilder.DropColumn(name: "WordPressUserName", table: "AppSettings");
        }
    }
}
