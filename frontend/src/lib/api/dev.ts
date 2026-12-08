import "server-only";
import { apiSend, type ApiResult, type VisitorContext } from "./client";

/** The developer portal's API. Only a game's developers (and admins) can read or change a game;
 *  everyone else gets 404. Every call is per visitor and never cached.
**/

export const rarityTiers = ["common", "uncommon", "rare", "epic", "legendary"] as const;
export const achievementKinds = ["progression", "win_condition", "standard"] as const;
export const gamePlatforms = ["windows", "linux", "macos", "steam_deck"] as const;
export const buildPlatforms = ["windows", "linux", "macos"] as const;
export const buildArchs = ["x86_64", "arm64"] as const;
export const toggleClassifications = ["assist", "allowed"] as const;

export type RarityTier = (typeof rarityTiers)[number];
export type AchievementKind = (typeof achievementKinds)[number];
export type GamePlatform = (typeof gamePlatforms)[number];
export type DraftStatus = "editing" | "in_review" | "returned";

export interface LocalizedText {
  en: string;
  es?: string | null;
  pt?: string | null;
}

export interface AchievementInput {
  apiKeyName: string;
  title: LocalizedText;
  description: LocalizedText;
  points: number;
  rarityTier: RarityTier;
  kind: AchievementKind;
  progressionStep: number | null;
}

export interface DevGameSummary {
  slug: string;
  title: string;
  setStatus: string;
  draftStatus: DraftStatus | null;
  hasActiveKey: boolean;
}

export interface DevGameDetails {
  summary: LocalizedText;
  platforms: GamePlatform[];
  repoUrl: string | null;
  license: string | null;
  latestVersion: string | null;
  releasedAt: string | null;
  steamGridDbId: number | null;
}

export interface DevBuild {
  id: string;
  platform: string;
  arch: string;
  sha256: string;
  label: string;
  createdAt: string;
  retiredAt: string | null;
}

export interface DevToggle {
  key: string;
  classification: (typeof toggleClassifications)[number];
}

export interface DevMod {
  modId: string;
  version: string;
}

export interface DevKey {
  keyId: string;
  createdAt: string;
  retiredAt: string | null;
}

export interface DevGame {
  id: string;
  slug: string;
  title: string;
  details: DevGameDetails;
  set: {
    status: string;
    revision: number;
    live: AchievementInput[];
    draft: {
      status: DraftStatus;
      achievements: AchievementInput[];
      reviewNote: string | null;
      updatedAt: string;
      submittedAt: string | null;
    } | null;
  };
  builds: DevBuild[];
  toggles: DevToggle[];
  mods: DevMod[];
  keys: DevKey[];
  developers: string[];
}

const base = "/api/v1/dev/games";
const game = (slug: string) => `${base}/${encodeURIComponent(slug)}`;

export const getDevGames = (visitor: VisitorContext) => apiSend<DevGameSummary[]>("GET", base, undefined, visitor);

export const getDevGame = (slug: string, visitor: VisitorContext) => apiSend<DevGame>("GET", game(slug), undefined, visitor);

// One change in the portal; the API validates every one again.
export type DevOperation =
  | { op: "details"; details: DevGameDetails }
  | { op: "save_draft"; achievements: AchievementInput[] }
  | { op: "discard_draft" }
  | { op: "submit_draft" }
  | { op: "add_build"; platform: string; arch: string; sha256: string; label: string }
  | { op: "retire_build"; buildId: string }
  | { op: "toggles"; toggles: DevToggle[] }
  | { op: "mods"; mods: DevMod[] }
  | { op: "issue_key" }
  | { op: "retire_key"; keyId: string };

export function runDevOperation(slug: string, operation: DevOperation, visitor: VisitorContext): Promise<ApiResult<unknown>> {
  const path = game(slug);
  switch (operation.op) {
    case "details":
      return apiSend("PUT", `${path}/details`, operation.details, visitor);
    case "save_draft":
      return apiSend("PUT", `${path}/set/draft`, { achievements: operation.achievements }, visitor);
    case "discard_draft":
      return apiSend("DELETE", `${path}/set/draft`, undefined, visitor);
    case "submit_draft":
      return apiSend("POST", `${path}/set/draft/submit`, undefined, visitor);
    case "add_build": {
      const { platform, arch, sha256, label } = operation;
      return apiSend("POST", `${path}/builds`, { platform, arch, sha256, label }, visitor);
    }
    case "retire_build":
      return apiSend("POST", `${path}/builds/${encodeURIComponent(operation.buildId)}/retire`, undefined, visitor);
    case "toggles":
      return apiSend("PUT", `${path}/toggles`, { toggles: operation.toggles }, visitor);
    case "mods":
      return apiSend("PUT", `${path}/mods`, { mods: operation.mods }, visitor);
    case "issue_key":
      return apiSend<{ keyId: string; key: string }>("POST", `${path}/keys`, undefined, visitor);
    case "retire_key":
      return apiSend("POST", `${path}/keys/${encodeURIComponent(operation.keyId)}/retire`, undefined, visitor);
  }
}
