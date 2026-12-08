import type { GameSummary } from "@/lib/api/games";

/** Sample medals and subsets shown on public profiles until scoring exists: the same real games
 *  for everyone, always labeled as sample data. Delete this file when the API returns real medals
 *  and subsets.
**/
const sampleGames = (games: GameSummary[]) => games.filter((game) => game.achievementCount > 0);

export const medalTiers = ["platinum", "gold", "silver"] as const;
export type MedalTier = (typeof medalTiers)[number];

// How many games each medal card can feature; players will choose them once medals are real.
const maxFeaturedGames: Record<MedalTier, number> = { platinum: 4, gold: 1, silver: 1 };

// Sample totals larger than the featured games, to show that a card lists only some of them.
const sampleTotals: Partial<Record<MedalTier, number>> = { platinum: 7 };

export interface SampleMedal {
  tier: MedalTier;
  // The games shown on the medal card; empty when the player has none of this tier.
  featured: GameSummary[];
  total: number;
}

/** Sample medals: a game counts once, at its highest tier. Platinum features four games out of a
 *  larger total, to show that the total can be higher, and Silver stays empty to show that state.
**/
export function sampleMedals(games: GameSummary[]): SampleMedal[] {
  const listed = sampleGames(games);
  const earned: Record<MedalTier, GameSummary[]> = {
    platinum: [listed[0], ...listed.slice(2, 5)].filter((game): game is GameSummary => game !== undefined),
    gold: listed.slice(1, 2),
    silver: [],
  };
  return medalTiers.map((tier) => ({
    tier,
    featured: earned[tier].slice(0, maxFeaturedGames[tier]),
    total: Math.max(earned[tier].length, sampleTotals[tier] ?? 0),
  }));
}

export type SubsetType = "dlc" | "mod" | "randomizer" | "challenge";
export type SubsetStatus = "mastered" | "beaten";

export interface SampleSubset {
  game: GameSummary;
  type: SubsetType;
  status: SubsetStatus;
}

// Sample subset results; no game has real subsets yet, so they're named by type.
export function sampleSubsets(games: GameSummary[]): SampleSubset[] {
  const listed = sampleGames(games);
  const samples: { game: number; type: SubsetType; status: SubsetStatus }[] = [
    { game: 0, type: "challenge", status: "mastered" },
    { game: 0, type: "dlc", status: "beaten" },
    { game: 1, type: "randomizer", status: "beaten" },
  ];
  return samples.flatMap(({ game: index, type, status }) => {
    const game = listed[index];
    return game ? [{ game, type, status }] : [];
  });
}
