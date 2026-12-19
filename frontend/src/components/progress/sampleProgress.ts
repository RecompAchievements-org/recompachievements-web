import type { GameSummary } from "@/lib/api/games";

/** Sample subsets shown on public profiles until subsets exist: the same real games for everyone,
 *  always labeled as sample data. Delete this file when the API returns real subsets.
**/
const sampleGames = (games: GameSummary[]) => games.filter((game) => game.achievementCount > 0);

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
