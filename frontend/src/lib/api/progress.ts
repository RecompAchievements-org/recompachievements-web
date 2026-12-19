import "server-only";
import type { Locale } from "@/i18n/config";
import { devGameUnlocks, devMockPlayer, devPlaytime, devProgress, devProgressOn } from "@/lib/devtools/mocks";
import type { MedalTier } from "@/lib/medals";
import { apiSend, type ApiResult, type VisitorContext } from "./client";
import type { AchievementIconUrls, GameArt, RarityTier, SetStatus } from "./games";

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
  // Time played online, in seconds.
  playedSeconds: number;
  // The player's medal for the game, if any.
  medal: MedalTier | null;
}

// How many medals of a tier the player holds and the games its profile card features, in order.
export interface MedalSummary {
  tier: MedalTier;
  total: number;
  featured: ProgressGame[];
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
  icon: AchievementIconUrls | null;
}

// Games come most recently played first; medals has one entry per tier, Platinum first.
export interface PlayerProgress {
  unlocked: number;
  hardcoreUnlocked: number;
  points: number;
  medals: MedalSummary[];
  games: GameProgress[];
  recent: RecentUnlock[];
}

// hardcoreOn is null while the unlock is softcore only.
export interface GameUnlock {
  apiKeyName: string;
  unlockedOn: string;
  hardcoreOn: string | null;
}

// A player's achievements in one game, the time they've played it online in seconds, and their medal for it.
export interface PlayerGameUnlocks {
  unlocks: GameUnlock[];
  playedSeconds: number;
  medal: MedalTier | null;
}

/** Progress changes with every unlock, so it's loaded per request (never cached) with the
 *  visitor's IP; a disabled player disappears at once.
**/
export async function getPlayerProgress(username: string, locale: Locale, visitor: VisitorContext): Promise<ApiResult<PlayerProgress>> {
  const loaded = await apiSend<PlayerProgress>("GET", `/api/v1/users/${encodeURIComponent(username)}/progress?lang=${locale}`, undefined, visitor);
  // A player that exists only in the developer menu's mocks gets mock progress too.
  const mockPlayer = !loaded.ok && loaded.status === 404 ? await devMockPlayer(username, locale) : null;
  if (!loaded.ok && !mockPlayer) return loaded;
  const mock = await devProgress(locale);
  const progress = mock ?? (loaded.ok ? loaded.data : { unlocked: 0, hardcoreUnlocked: 0, points: 0, medals: [], games: [], recent: [] });
  const games = await Promise.all(progress.games.map(async (game, index) => ({ ...game, playedSeconds: (await devPlaytime(index)) ?? game.playedSeconds })));
  return { ok: true, status: 200, data: { ...progress, games } };
}

/** Whether a game page marks the signed-in player's unlocks: only published sets take unlocks,
 *  but the developer menu's mock progress marks preview sets too.
**/
export async function marksViewerUnlocks(setStatus: SetStatus): Promise<boolean> {
  return setStatus === "published" || (await devProgressOn());
}

export async function getGameUnlocks(username: string, slug: string, visitor: VisitorContext): Promise<ApiResult<PlayerGameUnlocks>> {
  const mock = await devGameUnlocks(slug);
  const result: ApiResult<PlayerGameUnlocks> = mock
    ? { ok: true, status: 200, data: mock }
    : await apiSend<PlayerGameUnlocks>("GET", `/api/v1/users/${encodeURIComponent(username)}/games/${encodeURIComponent(slug)}/unlocks`, undefined, visitor);
  if (!result.ok) return result;
  return { ...result, data: { ...result.data, playedSeconds: (await devPlaytime(2)) ?? result.data.playedSeconds } };
}

// Whole percent, rounded down, so a game shows 100% only when it's complete.
export function completionPercent({ unlocked, achievementCount }: Pick<GameProgress, "unlocked" | "achievementCount">): number {
  return achievementCount > 0 ? Math.floor((unlocked / achievementCount) * 100) : 0;
}

// A whole UTC day from the API ("2026-12-01") as a Date for formatDate with timeZone "UTC".
export const dayDate = (day: string) => new Date(`${day}T00:00:00Z`);
