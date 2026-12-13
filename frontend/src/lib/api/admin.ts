import "server-only";
import type { Locale } from "@/i18n/config";
import type { BadgeKind } from "@/lib/badges";
import { apiSend, type ApiResult, type VisitorContext } from "./client";
import type { PlayerAvatar } from "./accounts";
import type { GamePlatform, LocalizedText } from "./dev";
import type { GameCredit, RarityTier } from "./games";
import type { UserRole } from "./moderation";

/** The admin area's API. Everything answers 404 to anyone but an enabled admin; every call is per
 *  visitor and never cached.
**/

export const originalPlatforms = ["n64", "gamecube", "wii", "switch", "ps1", "ps2", "ps3", "ps4", "xbox", "xbox360"] as const;
export const artModes = ["auto", "none", "custom"] as const;

export type ArtMode = (typeof artModes)[number];

export interface ArtImage {
  url: string;
  sourceUrl: string;
  author: string;
}

export interface AdminGameSummary {
  slug: string;
  title: string;
  featured: boolean;
  readyAt: string | null;
  displayOrder: number;
  setStatus: string;
  achievementCount: number;
  developers: string[];
}

export interface AdminAction {
  id: string;
  adminUsername: string | null;
  action: string;
  gameSlug: string | null;
  targetUsername: string | null;
  detail: string | null;
  reason: string | null;
  createdAt: string;
}

export interface AdminGame {
  id: string;
  slug: string;
  title: string;
  originalPlatform: string;
  originalGame: string;
  featured: boolean;
  readyAt: string | null;
  displayOrder: number;
  artMode: ArtMode;
  cover: ArtImage | null;
  hero: ArtImage | null;
  icon: ArtImage | null;
  credits: GameCredit[];
  steamGridDbId: number | null;
  setStatus: string;
  achievementCount: number;
  hasVerifiedBuild: boolean;
  developers: { username: string; addedAt: string; addedBy: string | null }[];
  keys: { keyId: string; createdAt: string; createdBy: string | null; retiredAt: string | null; retiredBy: string | null }[];
  recentActions: AdminAction[];
}

const base = "/api/v1/admin";
const name = encodeURIComponent;

export const getAdminGames = (visitor: VisitorContext) => apiSend<AdminGameSummary[]>("GET", `${base}/games`, undefined, visitor);

export const getAdminGame = (slug: string, visitor: VisitorContext) => apiSend<AdminGame>("GET", `${base}/games/${name(slug)}`, undefined, visitor);

// An account found by the admin search, shown with its photo so admins confirm who they pick.
export interface AdminUser {
  username: string;
  role: UserRole;
  avatar: PlayerAvatar | null;
  createdAt: string;
}

export const searchAdminUsers = (query: string, visitor: VisitorContext) =>
  apiSend<AdminUser[]>("GET", `${base}/users?query=${name(query)}`, undefined, visitor);

// One catalog badge for a player: grantedAt is set when they hold it; grantable ones are given by admins.
export interface AdminBadge {
  key: string;
  kind: BadgeKind;
  rarity: RarityTier;
  name: string;
  description: string;
  grantable: boolean;
  grantedAt: string | null;
}

export const getAdminUserBadges = (username: string, locale: Locale, visitor: VisitorContext) =>
  apiSend<{ username: string; badges: AdminBadge[] }>("GET", `${base}/users/${name(username)}/badges?lang=${locale}`, undefined, visitor);

export function getAdminLog(before: string | null, visitor: VisitorContext) {
  return apiSend<{ actions: AdminAction[]; nextCursor: string | null }>("GET", `${base}/log${before ? `?before=${name(before)}` : ""}`, undefined, visitor);
}

// One change in the admin area; the API validates every one again.
export type AdminOperation =
  | { op: "create_game"; slug: string; title: string; originalPlatform: string; originalGame: string; platforms: GamePlatform[]; summary: LocalizedText }
  | {
      op: "update_game";
      slug: string;
      title: string;
      originalPlatform: string;
      originalGame: string;
      featured: boolean;
      displayOrder: number;
      artMode: ArtMode;
      cover: ArtImage | null;
      hero: ArtImage | null;
      icon: ArtImage | null;
      credits: GameCredit[];
    }
  | { op: "release_game"; slug: string }
  | { op: "withdraw_game"; slug: string }
  | { op: "add_developer"; slug: string; username: string }
  | { op: "remove_developer"; slug: string; username: string; reason: string }
  | { op: "retire_key"; slug: string; keyId: string; reason: string }
  | { op: "grant_badge"; username: string; key: string; reason: string }
  | { op: "revoke_badge"; username: string; key: string; reason: string };

export function runAdminOperation(operation: AdminOperation, visitor: VisitorContext): Promise<ApiResult<unknown>> {
  switch (operation.op) {
    case "create_game": {
      const { slug, title, originalPlatform, originalGame, platforms, summary } = operation;
      return apiSend("POST", `${base}/games`, { slug, title, originalPlatform, originalGame, platforms, summary }, visitor);
    }
    case "update_game": {
      const { slug, title, originalPlatform, originalGame, featured, displayOrder, artMode, cover, hero, icon, credits } = operation;
      return apiSend("PUT", `${base}/games/${name(slug)}`, { title, originalPlatform, originalGame, featured, displayOrder, artMode, cover, hero, icon, credits }, visitor);
    }
    case "release_game":
      return apiSend("POST", `${base}/games/${name(operation.slug)}/ready`, undefined, visitor);
    case "withdraw_game":
      return apiSend("POST", `${base}/games/${name(operation.slug)}/ready/withdraw`, undefined, visitor);
    case "add_developer":
      return apiSend("POST", `${base}/games/${name(operation.slug)}/developers`, { username: operation.username }, visitor);
    case "remove_developer":
      return apiSend("POST", `${base}/games/${name(operation.slug)}/developers/${name(operation.username)}/remove`, { reason: operation.reason }, visitor);
    case "retire_key":
      return apiSend("POST", `${base}/games/${name(operation.slug)}/keys/${name(operation.keyId)}/retire`, { reason: operation.reason }, visitor);
    case "grant_badge":
      return apiSend("POST", `${base}/users/${name(operation.username)}/badges/${name(operation.key)}`, { reason: operation.reason }, visitor);
    case "revoke_badge":
      return apiSend("POST", `${base}/users/${name(operation.username)}/badges/${name(operation.key)}/revoke`, { reason: operation.reason }, visitor);
  }
}
