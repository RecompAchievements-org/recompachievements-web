import "server-only";
import type { Locale } from "@/i18n/config";
import { apiSend, type VisitorContext } from "./client";
import type { GameArt, RarityTier } from "./games";

export interface ProgressGame {
  slug: string;
  title: string;
  originalPlatform: string;
  art: GameArt | null;
}

// A player's completion of one game's core set; dates are whole UTC days ("2026-12-01").
export interface GameProgress {
  game: ProgressGame;
  achievementCount: number;
  totalPoints: number;
  unlocked: number;
  hardcoreUnlocked: number;
  points: number;
  lastPlayedOn: string;
}

export interface RecentUnlock {
  gameSlug: string;
  gameTitle: string;
  apiKeyName: string;
  title: string;
  points: number;
  rarityTier: RarityTier;
  hardcore: boolean;
  unlockedOn: string;
}

// Games come most recently played first.
export interface PlayerProgress {
  unlocked: number;
  hardcoreUnlocked: number;
  points: number;
  games: GameProgress[];
  recent: RecentUnlock[];
}

// hardcoreOn is null while the unlock is softcore only.
export interface GameUnlock {
  apiKeyName: string;
  unlockedOn: string;
  hardcoreOn: string | null;
}

/** Progress changes with every unlock, so it's loaded per request (never cached) with the
 *  visitor's IP; a disabled player disappears at once.
**/
export const getPlayerProgress = (username: string, locale: Locale, visitor: VisitorContext) =>
  apiSend<PlayerProgress>("GET", `/api/v1/users/${encodeURIComponent(username)}/progress?lang=${locale}`, undefined, visitor);

export const getGameUnlocks = (username: string, slug: string, visitor: VisitorContext) =>
  apiSend<GameUnlock[]>("GET", `/api/v1/users/${encodeURIComponent(username)}/games/${encodeURIComponent(slug)}/unlocks`, undefined, visitor);

// Whole percent, rounded down, so a game shows 100% only when it's complete.
export function completionPercent({ unlocked, achievementCount }: Pick<GameProgress, "unlocked" | "achievementCount">): number {
  return achievementCount > 0 ? Math.floor((unlocked / achievementCount) * 100) : 0;
}

// A whole UTC day from the API ("2026-12-01") as a Date for formatDate with timeZone "UTC".
export const dayDate = (day: string) => new Date(`${day}T00:00:00Z`);
