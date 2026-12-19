using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecompAchievements.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AchievementIcons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "icon_key",
                table: "achievements",
                type: "character varying(96)",
                maxLength: 96,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "achievement_icons",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uploaded_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_achievement_icons", x => x.key);
                    table.ForeignKey(
                        name: "fk_achievement_icons_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "game_moderation_actions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    moderator_id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    api_key_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    detail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_moderation_actions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_achievements_icon_key",
                table: "achievements",
                column: "icon_key");

            migrationBuilder.CreateIndex(
                name: "ix_achievement_icons_game_id",
                table: "achievement_icons",
                column: "game_id");

            migrationBuilder.AddForeignKey(
                name: "fk_achievements_achievement_icons_icon_key",
                table: "achievements",
                column: "icon_key",
                principalTable: "achievement_icons",
                principalColumn: "key");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_achievements_achievement_icons_icon_key",
                table: "achievements");

            migrationBuilder.DropTable(
                name: "achievement_icons");

            migrationBuilder.DropTable(
                name: "game_moderation_actions");

            migrationBuilder.DropIndex(
                name: "ix_achievements_icon_key",
                table: "achievements");

            migrationBuilder.DropColumn(
                name: "icon_key",
                table: "achievements");
        }
    }
}
