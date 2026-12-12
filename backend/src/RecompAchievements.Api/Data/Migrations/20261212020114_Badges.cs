using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861 // Generated migration: constant column arrays run once at startup.

namespace RecompAchievements.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Badges : Migration
    {
        /** Gives accounts that existed before badges the automatic badges they had already earned,
         *  dated by when they earned them. Alpha Tester goes to accounts created before
         *  2027-01-01T00:00:00Z, the same moment as AlphaPhase:EndsAt in production. Safe to run
         *  again: held badges are skipped.
        **/
        internal const string AwardExistingAccountsSql = """
            INSERT INTO user_badges (user_id, badge_key, granted_at)
            SELECT id, 'community_member', created_at FROM users WHERE email_confirmed
            ON CONFLICT DO NOTHING;

            INSERT INTO user_badges (user_id, badge_key, granted_at)
            SELECT author_id, 'first_comment', MIN(created_at) FROM comments GROUP BY author_id
            ON CONFLICT DO NOTHING;

            INSERT INTO user_badges (user_id, badge_key, granted_at)
            SELECT id, 'alpha_tester', created_at FROM users WHERE created_at < TIMESTAMPTZ '2027-01-01T00:00:00Z'
            ON CONFLICT DO NOTHING;

            INSERT INTO user_badges (user_id, badge_key, granted_at)
            SELECT user_id, 'developer', MIN(added_at) FROM game_developers GROUP BY user_id
            ON CONFLICT DO NOTHING;

            INSERT INTO user_badges (user_id, badge_key, granted_at)
            SELECT id, CASE role WHEN 'admin' THEN 'admin' ELSE 'moderator' END, created_at
            FROM users WHERE role IN ('moderator', 'admin')
            ON CONFLICT DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "user_badges",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    badge_key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    granted_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    banner_position = table.Column<int>(type: "integer", nullable: true),
                    photo_position = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_badges", x => new { x.user_id, x.badge_key });
                    table.CheckConstraint("ck_user_badges_banner_position", "banner_position BETWEEN 1 AND 6");
                    table.CheckConstraint("ck_user_badges_photo_position", "photo_position BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "fk_user_badges_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_user_badges_user_id_banner_position",
                table: "user_badges",
                columns: new[] { "user_id", "banner_position" },
                unique: true,
                filter: "banner_position IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_user_badges_user_id_photo_position",
                table: "user_badges",
                columns: new[] { "user_id", "photo_position" },
                unique: true,
                filter: "photo_position IS NOT NULL");

            migrationBuilder.Sql(AwardExistingAccountsSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_badges");
        }
    }
}
