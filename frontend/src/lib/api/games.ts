import "server-only";
import { cacheLife, cacheTag } from "next/cache";
import type { Locale } from "@/i18n/config";
import { devReadyCount, mockGameCredits, mockReadyAt } from "@/lib/devtools/readyMocks";
import type { PlayerAvatar } from "./accounts";
import { apiGet } from "./client";

export type RarityTier = "common" | "uncommon" | "rare" | "epic" | "legendary";
export type AchievementKind = "progression" | "win_condition" | "standard";
export type SetStatus = "preview" | "published";

// One SteamGridDB image: its CDN link, its SteamGridDB page, and the artist to credit.
export interface ArtImage {
  url: string;
  sourceUrl: string;
  author: string;
}

// A game's curated art; any image can be missing (generated art is shown instead).
export interface GameArt {
  cover: ArtImage | null;
  hero: ArtImage | null;
  icon: ArtImage | null;
}

export interface GameSummary {
  slug: string;
  title: string;
  originalPlatform: string;
  platforms: string[];
  summary: string;
  setStatus: SetStatus;
  achievementCount: number;
  totalPoints: number;
  featured: boolean;
  // The game's place in the home page slider among featured games, lower first.
  sliderOrder: number;
  latestVersion: string | null;
  releasedAt: string | null;
  // When an admin released the game to Ready to Play; null when it isn't there.
  readyAt: string | null;
  art: GameArt | null;
}

export interface GameDeveloper {
  username: string;
  avatar: PlayerAvatar | null;
}

// Someone credited without an account here, by name and an optional link.
export interface GameCredit {
  name: string;
  url: string | null;
}

// Who made a recomp: its public developer accounts and the names its developers or admins credit.
export interface GameCredits {
  developers: GameDeveloper[];
  others: GameCredit[];
}

export interface ReadyGame {
  game: GameSummary;
  credits: GameCredits;
}

// An achievement's square icon (96px and 256px WebP), uploaded by the game's developers.
export interface AchievementIconUrls {
  small: string;
  large: string;
}

export interface Achievement {
  apiKeyName: string;
  title: string;
  description: string;
  points: number;
  rarityTier: RarityTier;
  kind: AchievementKind;
  progressionStep: number | null;
  icon: AchievementIconUrls | null;
}

export interface GameDetail {
  slug: string;
  title: string;
  originalPlatform: string;
  platforms: string[];
  summary: string;
  originalGame: string;
  repoUrl: string | null;
  license: string | null;
  latestVersion: string | null;
  releasedAt: string | null;
  readyAt: string | null;
  art: GameArt | null;
  credits: GameCredits;
  coreSet: {
    status: SetStatus;
    achievementCount: number;
    totalPoints: number;
    achievements: Achievement[];
  };
}

/** Game data changes rarely (a developer saving details in the developer portal or an admin change,
 *  which update these tags, or a set approved in review), so results are cached for hours and shared
 *  by every visitor. Failures throw and are not cached. Under `next dev`, the developer menu's
 *  ready-games mock marks the first games as Ready to Play on top of the cached data.
**/
export async function getGames(locale: Locale): Promise<GameSummary[]> {
  const games = await loadGames(locale);
  const mocked = await devReadyCount();
  return mocked === 0 ? games : games.map((game, index) => (index < mocked ? { ...game, readyAt: mockReadyAt(index) } : game));
}

async function loadGames(locale: Locale): Promise<GameSummary[]> {
  "use cache";
  cacheLife("hours");
  cacheTag("games");

  const result = await apiGet<GameSummary[]>(`/api/v1/games?lang=${locale}`);
  if (!result.ok) throw new Error(`Loading games failed with status ${result.status}.`);
  return result.data;
}

// Returns null for an unknown slug.
export async function getGame(slug: string, locale: Locale): Promise<GameDetail | null> {
  const game = await loadGame(slug, locale);
  const mocked = await devReadyCount();
  if (!game || mocked === 0) return game;
  const index = (await loadGames(locale)).findIndex((summary) => summary.slug === slug);
  return index >= 0 && index < mocked ? { ...game, readyAt: mockReadyAt(index), credits: mockGameCredits(index) } : game;
}

async function loadGame(slug: string, locale: Locale): Promise<GameDetail | null> {
  "use cache";
  cacheLife("hours");
  cacheTag("games", `game:${slug}`);

  const result = await apiGet<GameDetail>(`/api/v1/games/${encodeURIComponent(slug)}?lang=${locale}`);
  if (result.ok) return result.data;
  if (result.status === 404) return null;
  throw new Error(`Loading game "${slug}" failed with status ${result.status}.`);
}

// Games in Ready to Play, the most recently released first, with who made each one.
export async function getReadyGames(locale: Locale): Promise<ReadyGame[]> {
  const mocked = await devReadyCount();
  if (mocked > 0) {
    const games = (await loadGames(locale)).slice(0, mocked);
    return games.map((game, index) => ({ game: { ...game, readyAt: mockReadyAt(index) }, credits: mockGameCredits(index) }));
  }
  return loadReadyGames(locale);
}

async function loadReadyGames(locale: Locale): Promise<ReadyGame[]> {
  "use cache";
  cacheLife("hours");
  cacheTag("games");

  const result = await apiGet<ReadyGame[]>(`/api/v1/games/ready?lang=${locale}`);
  if (!result.ok) throw new Error(`Loading ready games failed with status ${result.status}.`);
  return result.data;
}
