using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecompAchievements.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GameListOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "display_order",
                table: "games",
                newName: "slider_order");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "listed_at",
                table: "games",
                type: "timestamp with time zone",
                nullable: true);

            /** Games already public went public with their set's first approval; games public from
             *  before set reviews existed use the day they were created.
            **/
            migrationBuilder.Sql("""
                UPDATE games AS g
                SET listed_at = COALESCE(
                    (SELECT MIN(r.created_at) FROM set_reviews AS r
                     WHERE r.game_id = g.id AND r.decision IN ('approved', 'approved_preview')),
                    g.created_at)
                WHERE EXISTS (
                    SELECT 1 FROM achievement_sets AS s
                    JOIN achievements AS a ON a.set_id = s.id
                    WHERE s.game_id = g.id AND s.kind = 'core');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "listed_at",
                table: "games");

            migrationBuilder.RenameColumn(
                name: "slider_order",
                table: "games",
                newName: "display_order");
        }
    }
}
