import "server-only";
import { cacheLife } from "next/cache";
import type { Locale } from "@/i18n/config";
import type { PlayerAvatar, StaffRole } from "./accounts";
import { devPresence, devStats } from "@/lib/devtools/mocks";
import { apiGet } from "./client";
import type { GameArt } from "./games";

export interface PresenceGame {
  slug: string;
  title: string;
  originalPlatform: string;
  art: GameArt | null;
}

// What a player is playing right now; text is the game's presence line, or null to show the game.
export interface PlayerPresence {
  game: PresenceGame;
  text: string | null;
}

export interface PresencePlayer {
  username: string;
  avatar: PlayerAvatar | null;
  role: StaffRole | null;
  presence: PlayerPresence;
}

// Players online in one half-hour slot of the last 24 hours, oldest first.
export interface PresenceSlot {
  start: string;
  players: number;
}

/** Who is playing now: playingCount counts every player in a game, players lists up to 20 of those
 *  who show it (newest first), and history covers the last 24 hours.
**/
export interface Presence {
  playingCount: number;
  players: PresencePlayer[];
  history: PresenceSlot[];
}

// Platform totals; softcoreUnlocks counts only unlocks not upgraded to hardcore.
export interface PlatformStats {
  games: number;
  achievements: number;
  players: number;
  hardcoreUnlocks: number;
  softcoreUnlocks: number;
  hoursPlayed: number;
}

/** Shared by every visitor and refreshed every minute. Its short lifetime keeps it out of the
 *  prerendered page, so it's always resolved at request time inside its <Suspense>. The players
 *  depend on the language (their presence text); the history doesn't, so it's cached once for all.
**/
export async function getPresence(locale: Locale): Promise<Presence> {
  const mock = await devPresence(locale);
  if (mock) return mock;
  const [live, history] = await Promise.all([loadLivePlayers(locale), loadPresenceHistory()]);
  return { ...live, history };
}

async function loadLivePlayers(locale: Locale): Promise<Omit<Presence, "history">> {
  "use cache";
  cacheLife({ stale: 30, revalidate: 60, expire: 120 });

  const result = await apiGet<Omit<Presence, "history">>(`/api/v1/presence?lang=${locale}`);
  if (!result.ok) throw new Error(`Loading presence failed with status ${result.status}.`);
  return result.data;
}

async function loadPresenceHistory(): Promise<PresenceSlot[]> {
  "use cache";
  cacheLife({ stale: 30, revalidate: 60, expire: 120 });

  const result = await apiGet<PresenceSlot[]>("/api/v1/presence/history");
  if (!result.ok) throw new Error(`Loading presence history failed with status ${result.status}.`);
  return result.data;
}

export async function getPlatformStats(): Promise<PlatformStats> {
  return (await devStats()) ?? loadPlatformStats();
}

// Totals change slowly, so they're shared by every visitor and refreshed every hour.
async function loadPlatformStats(): Promise<PlatformStats> {
  "use cache";
  cacheLife("hours");

  const result = await apiGet<PlatformStats>("/api/v1/stats");
  if (!result.ok) throw new Error(`Loading platform stats failed with status ${result.status}.`);
  return result.data;
}
