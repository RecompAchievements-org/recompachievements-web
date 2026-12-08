#pragma warning disable CA1861 // Generated migration: constant column arrays run once at startup.
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecompAchievements.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class DeveloperPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "revision",
                table: "achievement_sets",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "achievement_set_drafts",
                columns: table => new
                {
                    set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    review_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    achievements = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_achievement_set_drafts", x => x.set_id);
                    table.ForeignKey(
                        name: "fk_achievement_set_drafts_achievement_sets_set_id",
                        column: x => x.set_id,
                        principalTable: "achievement_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "admin_actions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    detail = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "game_builds",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    arch = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    label = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_builds", x => x.id);
                    table.ForeignKey(
                        name: "fk_game_builds_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "game_developers",
                columns: table => new
                {
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_developers", x => new { x.game_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_game_developers_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_game_developers_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "game_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_id = table.Column<string>(type: "character(16)", fixedLength: true, maxLength: 16, nullable: false),
                    ciphertext = table.Column<byte[]>(type: "bytea", nullable: false),
                    master_key_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    retired_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_keys", x => x.id);
                    table.ForeignKey(
                        name: "fk_game_keys_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "game_toggles",
                columns: table => new
                {
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    classification = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_toggles", x => new { x.game_id, x.key });
                    table.ForeignKey(
                        name: "fk_game_toggles_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mod_allowlist",
                columns: table => new
                {
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mod_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mod_allowlist", x => new { x.game_id, x.mod_id, x.version });
                    table.ForeignKey(
                        name: "fk_mod_allowlist_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sdk_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    device_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sdk_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_sdk_tokens_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sdk_tokens_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "set_reviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    achievement_count = table.Column<int>(type: "integer", nullable: false),
                    submitted_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_set_reviews", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sdk_link_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_key_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    device_code_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    user_code = table.Column<string>(type: "character(8)", fixedLength: true, maxLength: 8, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    interval_seconds = table.Column<int>(type: "integer", nullable: false),
                    last_polled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sdk_link_requests", x => x.id);
                    table.ForeignKey(
                        name: "fk_sdk_link_requests_game_keys_game_key_id",
                        column: x => x.game_key_id,
                        principalTable: "game_keys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sdk_link_requests_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sdk_link_requests_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sdk_request_nonces",
                columns: table => new
                {
                    game_key_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nonce = table.Column<byte[]>(type: "bytea", maxLength: 16, nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sdk_request_nonces", x => new { x.game_key_id, x.nonce });
                    table.ForeignKey(
                        name: "fk_sdk_request_nonces_game_keys_game_key_id",
                        column: x => x.game_key_id,
                        principalTable: "game_keys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "game_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sdk_token_id = table.Column<Guid>(type: "uuid", nullable: true),
                    game_key_id = table.Column<Guid>(type: "uuid", nullable: true),
                    game_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    arch = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    build_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    offline = table.Column<bool>(type: "boolean", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    softcore_reasons = table.Column<string[]>(type: "text[]", nullable: false),
                    downgraded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    presence_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    mods = table.Column<string>(type: "jsonb", nullable: false),
                    presence_values = table.Column<string>(type: "jsonb", nullable: false),
                    toggles = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_sessions", x => x.id);
                    table.ForeignKey(
                        name: "fk_game_sessions_game_keys_game_key_id",
                        column: x => x.game_key_id,
                        principalTable: "game_keys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_game_sessions_games_game_id",
                        column: x => x.game_id,
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_game_sessions_sdk_tokens_sdk_token_id",
                        column: x => x.sdk_token_id,
                        principalTable: "sdk_tokens",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_game_sessions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_unlocks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    achievement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    softcore_unlocked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hardcore_unlocked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    build_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_unlocks", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_unlocks_achievements_achievement_id",
                        column: x => x.achievement_id,
                        principalTable: "achievements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_unlocks_game_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "game_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_user_unlocks_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_achievement_set_drafts_status",
                table: "achievement_set_drafts",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_game_id",
                table: "admin_actions",
                column: "game_id");

            migrationBuilder.CreateIndex(
                name: "ix_game_builds_game_id_sha256",
                table: "game_builds",
                columns: new[] { "game_id", "sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_game_developers_user_id",
                table: "game_developers",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_game_keys_game_id",
                table: "game_keys",
                column: "game_id");

            migrationBuilder.CreateIndex(
                name: "ix_game_keys_key_id",
                table: "game_keys",
                column: "key_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_game_id",
                table: "game_sessions",
                column: "game_id");

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_game_key_id",
                table: "game_sessions",
                column: "game_key_id");

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_last_heartbeat_at",
                table: "game_sessions",
                column: "last_heartbeat_at",
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_party_id",
                table: "game_sessions",
                column: "party_id",
                filter: "party_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_sdk_token_id",
                table: "game_sessions",
                column: "sdk_token_id");

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_user_id_game_id",
                table: "game_sessions",
                columns: new[] { "user_id", "game_id" });

            migrationBuilder.CreateIndex(
                name: "ix_sdk_link_requests_device_code_hash",
                table: "sdk_link_requests",
                column: "device_code_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sdk_link_requests_expires_at",
                table: "sdk_link_requests",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_sdk_link_requests_game_id",
                table: "sdk_link_requests",
                column: "game_id");

            migrationBuilder.CreateIndex(
                name: "ix_sdk_link_requests_game_key_id",
                table: "sdk_link_requests",
                column: "game_key_id");

            migrationBuilder.CreateIndex(
                name: "ix_sdk_link_requests_user_code",
                table: "sdk_link_requests",
                column: "user_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sdk_link_requests_user_id",
                table: "sdk_link_requests",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_sdk_request_nonces_received_at",
                table: "sdk_request_nonces",
                column: "received_at");

            migrationBuilder.CreateIndex(
                name: "ix_sdk_tokens_game_id",
                table: "sdk_tokens",
                column: "game_id");

            migrationBuilder.CreateIndex(
                name: "ix_sdk_tokens_last_used_at",
                table: "sdk_tokens",
                column: "last_used_at");

            migrationBuilder.CreateIndex(
                name: "ix_sdk_tokens_token_hash",
                table: "sdk_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sdk_tokens_user_id_game_id",
                table: "sdk_tokens",
                columns: new[] { "user_id", "game_id" });

            migrationBuilder.CreateIndex(
                name: "ix_set_reviews_set_id",
                table: "set_reviews",
                column: "set_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_unlocks_achievement_id",
                table: "user_unlocks",
                column: "achievement_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_unlocks_session_id",
                table: "user_unlocks",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_unlocks_user_id_achievement_id",
                table: "user_unlocks",
                columns: new[] { "user_id", "achievement_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "achievement_set_drafts");

            migrationBuilder.DropTable(
                name: "admin_actions");

            migrationBuilder.DropTable(
                name: "game_builds");

            migrationBuilder.DropTable(
                name: "game_developers");

            migrationBuilder.DropTable(
                name: "game_toggles");

            migrationBuilder.DropTable(
                name: "mod_allowlist");

            migrationBuilder.DropTable(
                name: "sdk_link_requests");

            migrationBuilder.DropTable(
                name: "sdk_request_nonces");

            migrationBuilder.DropTable(
                name: "set_reviews");

            migrationBuilder.DropTable(
                name: "user_unlocks");

            migrationBuilder.DropTable(
                name: "game_sessions");

            migrationBuilder.DropTable(
                name: "game_keys");

            migrationBuilder.DropTable(
                name: "sdk_tokens");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "achievement_sets");
        }
    }
}
