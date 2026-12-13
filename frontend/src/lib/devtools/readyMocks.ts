import "server-only";
import type { GameCredits } from "@/lib/api/games";
import { getDevOptions } from "./options";

/** Mock Ready to Play data for the developer menu (only under `next dev`; see options.ts). Kept
 *  apart from mocks.ts, which loads games itself, so the games API can use it without a cycle.
**/

const hourMs = 60 * 60 * 1000;

// A full credit line, a very long username alone, and outside credits only.
const mockCredits: GameCredits[] = [
  {
    developers: [
      { username: "ashen_hunter", avatar: null },
      { username: "moonlit_dev", avatar: null },
    ],
    others: [
      { name: "The Upstream Port Team", url: "https://example.com/upstream" },
      { name: "Testers of the Hunter's Dream", url: null },
    ],
  },
  { developers: [{ username: "verylongusername_dev_two", avatar: null }], others: [] },
  { developers: [], others: [{ name: "Original Decompilation Contributors and Friends", url: "https://example.com/decomp" }] },
];

// How many of the first listed games the mock marks as ready; 0 when it's off.
export async function devReadyCount(): Promise<number> {
  const { ready } = await getDevOptions();
  return ready === "one" ? 1 : ready === "three" ? 3 : 0;
}

// Newest first: the first game was released most recently.
export const mockReadyAt = (index: number) => new Date(Date.now() - (index + 1) * 26 * hourMs).toISOString();

export const mockGameCredits = (index: number): GameCredits => mockCredits[index % mockCredits.length];
