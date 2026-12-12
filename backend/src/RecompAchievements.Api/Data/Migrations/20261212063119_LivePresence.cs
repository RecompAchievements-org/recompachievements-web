using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecompAchievements.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LivePresence : Migration
    {
        // The history index carries these columns so its query never visits the table.
        private static readonly string[] HistoryIndexInclude = ["started_at", "user_id"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "show_presence",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "played_seconds",
                table: "game_sessions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            /** Sessions played before playtime was measured get the span from start to last
             *  heartbeat, capped, since gaps inside them can't be told apart any more. Offline
             *  sessions stay at zero: their times came from the player's computer.
            **/
            migrationBuilder.Sql(
                """
                UPDATE game_sessions
                SET played_seconds = LEAST(GREATEST(EXTRACT(EPOCH FROM last_heartbeat_at - started_at), 0), 43200)::int
                WHERE NOT offline
                """);

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_last_heartbeat_at_online",
                table: "game_sessions",
                column: "last_heartbeat_at",
                filter: "NOT offline")
                .Annotation("Npgsql:IndexInclude", HistoryIndexInclude);

            migrationBuilder.CreateTable(
                name: "game_presence_templates",
                columns: table => new
                {
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    text = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_presence_templates", x => new { x.game_id, x.key });
                    table.ForeignKey(
                        name: "fk_game_presence_templates_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "game_presence_templates");

            migrationBuilder.DropIndex(
                name: "ix_game_sessions_last_heartbeat_at_online",
                table: "game_sessions");

            migrationBuilder.DropColumn(
                name: "show_presence",
                table: "users");

            migrationBuilder.DropColumn(
                name: "played_seconds",
                table: "game_sessions");
        }
    }
}
