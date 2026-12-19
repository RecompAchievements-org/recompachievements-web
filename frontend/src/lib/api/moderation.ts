import "server-only";
import { apiSend, type VisitorContext } from "./client";
import type { MedalTier } from "@/lib/medals";
import type { ReportReason } from "@/lib/moderationVocabulary";
import type { PlayerAvatar } from "./accounts";
import type { AchievementIconUrls, RarityTier } from "./games";

export type ReportTarget = "profile" | "photo" | "comment" | "achievements";
export type ReportStatus = "open" | "resolved" | "dismissed";
export type UserRole = "player" | "moderator" | "admin";

export interface ReportSummary {
  id: string;
  targetType: ReportTarget;
  reason: ReportReason;
  status: ReportStatus;
  reporterUsername: string | null;
  reportedUsername: string | null;
  details: string | null;
  createdAt: string;
}

export interface ModerationLogEntry {
  id: string;
  moderatorUsername: string | null;
  targetUsername: string | null;
  action: string;
  reason: string;
  evidence: string | null;
  expiresAt: string | null;
  createdAt: string;
}

/** One entry of the games moderation log. The game is null once it's deleted, and the achievement
 *  title once that achievement is gone; its API name stays.
**/
export interface GameModerationLogEntry {
  id: string;
  moderatorUsername: string | null;
  action: string;
  gameSlug: string | null;
  gameTitle: string | null;
  apiKeyName: string | null;
  achievementTitle: string | null;
  reason: string;
  createdAt: string;
}

export interface ModerationUser {
  username: string;
  role: UserRole;
  isEnabled: boolean;
  isMuted: boolean;
  mutedUntil: string | null;
  createdAt: string;
  lastActivityAt: string;
  avatar: PlayerAvatar | null;
  openReports: number;
  recentActions: ModerationLogEntry[];
}

export interface ReportDetail {
  report: ReportSummary;
  targetKey: string;
  snapshot: string | null;
  targetStillExists: boolean;
  resolvedByUsername: string | null;
  resolvedAt: string | null;
  resolutionNote: string | null;
  // Where a reported comment is shown, while it still exists.
  commentLocation: { kind: "wall" | "game"; key: string; page: number } | null;
  reportedUser: ModerationUser | null;
  // The game of an achievements report, while it still exists.
  gameSlug: string | null;
}

// A game where the player has unlocks, removed unlocks, or a block.
export interface ModerationGame {
  slug: string;
  title: string;
  unlocks: number;
  hardcoreUnlocks: number;
  removals: number;
  blocked: boolean;
}

export interface ModerationUnlock {
  apiKeyName: string;
  title: string;
  points: number;
  softcoreUnlockedAt: string;
  hardcoreUnlockedAt: string | null;
  sessionId: string | null;
  rarityTier: RarityTier;
  icon: AchievementIconUrls | null;
}

export interface ModerationSession {
  id: string;
  gameVersion: string;
  platform: string;
  arch: string;
  buildHash: string;
  // The verified build's label, or null when the hash isn't a registered build.
  verifiedBuild: string | null;
  verifiedBuildRetired: boolean;
  toggles: { key: string; enabled: boolean }[];
  mods: { id: string; version: string }[];
  offline: boolean;
  partyId: string | null;
  partyMembers: string[];
  softcoreReasons: string[];
  downgradedAt: string | null;
  startedAt: string;
  endedAt: string | null;
}

export interface UnlockRemoval {
  id: string;
  apiKeyName: string;
  title: string;
  kind: "remove" | "downgrade";
  softcoreUnlockedAt: string;
  hardcoreUnlockedAt: string | null;
  moderatorUsername: string | null;
  reason: string;
  removedAt: string;
  restoredByUsername: string | null;
  restoredAt: string | null;
}

export interface ModerationGameDetail {
  username: string;
  role: UserRole;
  slug: string;
  title: string;
  block: { moderatorUsername: string | null; reason: string; createdAt: string } | null;
  // The player's medal for the game and when each tier was reached (a skipped tier has no date).
  medal: { tier: MedalTier; silverAt: string | null; goldAt: string | null; platinumAt: string | null } | null;
  unlocks: ModerationUnlock[];
  sessions: ModerationSession[];
  removals: UnlockRemoval[];
}

// A medal tier before and after an action on unlocks, null for none.
export interface MedalChange {
  from: MedalTier | null;
  to: MedalTier | null;
}

// medal is set when an action on a player's unlocks changed the game's medal.
export interface ModerationResult {
  status: string;
  cachePurged: boolean;
  medal: MedalChange | null;
}

const base = "/api/v1/moderation";
const name = encodeURIComponent;

export const createReport = (
  input: { targetType: ReportTarget; targetUsername: string; commentId: string | null; gameSlug: string | null; reason: ReportReason; details: string | null },
  visitor: VisitorContext,
) => apiSend<{ status: string }>("POST", "/api/v1/reports", input, visitor);

export function getReports(status: ReportStatus, before: string | null, visitor: VisitorContext) {
  const cursor = before ? `&before=${name(before)}` : "";
  return apiSend<{ reports: ReportSummary[]; nextCursor: string | null }>("GET", `${base}/reports?status=${status}${cursor}`, undefined, visitor);
}

export const getReport = (id: string, visitor: VisitorContext) => apiSend<ReportDetail>("GET", `${base}/reports/${name(id)}`, undefined, visitor);

export const getModerationUser = (username: string, visitor: VisitorContext) =>
  apiSend<ModerationUser>("GET", `${base}/users/${name(username)}`, undefined, visitor);

export const getModerationGames = (username: string, visitor: VisitorContext) =>
  apiSend<ModerationGame[]>("GET", `${base}/users/${name(username)}/games`, undefined, visitor);

export const getModerationGame = (username: string, slug: string, locale: string, visitor: VisitorContext) =>
  apiSend<ModerationGameDetail>("GET", `${base}/users/${name(username)}/games/${name(slug)}?lang=${locale}`, undefined, visitor);

export const getPlayerModerationLog = (before: string | null, visitor: VisitorContext) =>
  apiSend<{ actions: ModerationLogEntry[]; nextCursor: string | null }>("GET", `${base}/log/players${before ? `?before=${name(before)}` : ""}`, undefined, visitor);

export const getGameModerationLog = (before: string | null, locale: string, visitor: VisitorContext) =>
  apiSend<{ actions: GameModerationLogEntry[]; nextCursor: string | null }>(
    "GET",
    `${base}/log/games?lang=${locale}${before ? `&before=${name(before)}` : ""}`,
    undefined,
    visitor,
  );

export type ModerationOperation =
  | { op: "resolve" | "dismiss"; reportId: string; reason: string }
  | { op: "remove_comment"; commentId: string; reason: string; reportId: string | null }
  | { op: "remove_photo" | "legal_hold" | "disable"; username: string; reason: string; reportId: string | null }
  | { op: "mute"; username: string; reason: string; days: number; reportId: string | null }
  | { op: "unmute" | "enable"; username: string; reason: string }
  | { op: "role"; username: string; reason: string; role: UserRole }
  | {
      op: "remove_unlocks";
      username: string;
      slug: string;
      mode: "remove" | "downgrade";
      scope: { apiKeyNames: string[] } | { sessionId: string } | { all: true };
      blockGame: boolean;
      reason: string;
      reportId: string | null;
    }
  | { op: "restore_unlock"; username: string; slug: string; removalId: string; reason: string; reportId: string | null }
  | { op: "block_game" | "unblock_game"; username: string; slug: string; reason: string; reportId: string | null }
  | { op: "remove_achievement_icon"; slug: string; apiKeyName: string; reason: string };

export function runModeration(operation: ModerationOperation, visitor: VisitorContext) {
  const send = (method: "POST" | "PUT", path: string, body: unknown) => apiSend<ModerationResult>(method, `${base}${path}`, body, visitor);
  switch (operation.op) {
    case "resolve":
    case "dismiss":
      return send("POST", `/reports/${name(operation.reportId)}/${operation.op}`, { reason: operation.reason });
    case "remove_comment":
      return send("POST", `/comments/${name(operation.commentId)}/remove`, { reason: operation.reason, reportId: operation.reportId });
    case "remove_photo":
      return send("POST", `/users/${name(operation.username)}/photo/remove`, { reason: operation.reason, reportId: operation.reportId });
    case "legal_hold":
      return send("POST", `/users/${name(operation.username)}/photo/legal-hold`, { reason: operation.reason, reportId: operation.reportId });
    case "disable":
      return send("POST", `/users/${name(operation.username)}/disable`, { reason: operation.reason, reportId: operation.reportId });
    case "mute":
      return send("POST", `/users/${name(operation.username)}/mute`, { reason: operation.reason, days: operation.days, reportId: operation.reportId });
    case "unmute":
    case "enable":
      return send("POST", `/users/${name(operation.username)}/${operation.op}`, { reason: operation.reason });
    case "role":
      return send("PUT", `/users/${name(operation.username)}/role`, { role: operation.role, reason: operation.reason });
    case "remove_unlocks": {
      const { mode, scope, blockGame, reason, reportId } = operation;
      return send("POST", `/users/${name(operation.username)}/games/${name(operation.slug)}/unlocks/remove`, { mode, ...scope, blockGame, reason, reportId });
    }
    case "restore_unlock":
      return send("POST", `/users/${name(operation.username)}/games/${name(operation.slug)}/removals/${name(operation.removalId)}/restore`, {
        reason: operation.reason,
        reportId: operation.reportId,
      });
    case "block_game":
    case "unblock_game":
      return send("POST", `/users/${name(operation.username)}/games/${name(operation.slug)}/${operation.op === "block_game" ? "block" : "unblock"}`, {
        reason: operation.reason,
        reportId: operation.reportId,
      });
    case "remove_achievement_icon":
      return send("POST", `/games/${name(operation.slug)}/achievements/${name(operation.apiKeyName)}/icon/remove`, { reason: operation.reason });
  }
}
