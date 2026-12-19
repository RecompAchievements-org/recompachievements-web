import "server-only";
import type { AchievementKind, RarityTier } from "@/lib/achievementVocabulary";
import { apiSend, apiUpload, type ApiResult, type VisitorContext } from "./client";
import type { AchievementIconUrls, GameCredit } from "./games";

/** The developer portal's API. Only a game's developers (and admins) can read or change a game;
 *  everyone else gets 404. Every call is per visitor and never cached.
**/

export const gamePlatforms = ["windows", "linux", "macos", "steam_deck"] as const;
export const buildPlatforms = ["windows", "linux", "macos"] as const;
export const buildArchs = ["x86_64", "arm64"] as const;
export const toggleClassifications = ["assist", "allowed"] as const;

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
  // An icon uploaded for this game (its key from uploadAchievementIcon), or null for the placeholder.
  iconKey: string | null;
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
  credits: GameCredit[];
}

export interface DevBuild {
  id: string;
  platform: string;
  arch: string;
  sha256: string;
  label: string;
  createdAt: string;
  retiredAt: string | null;
  // Whether a session has reported this build; only an unused build can be deleted.
  inUse: boolean;
}

export interface DevToggle {
  key: string;
  classification: (typeof toggleClassifications)[number];
}

export interface DevMod {
  modId: string;
  version: string;
}

// The text shown for one presence key, in each site language (English required).
export interface DevPresenceTemplate {
  key: string;
  text: LocalizedText;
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
      publicationRequested: boolean;
    } | null;
    // The URLs of every icon the live set and the draft use, by key.
    icons: Record<string, AchievementIconUrls>;
  };
  builds: DevBuild[];
  toggles: DevToggle[];
  mods: DevMod[];
  presenceTemplates: DevPresenceTemplate[];
  keys: DevKey[];
  developers: string[];
}

const base = "/api/v1/dev/games";
const game = (slug: string) => `${base}/${encodeURIComponent(slug)}`;

export const getDevGames = (visitor: VisitorContext) => apiSend<DevGameSummary[]>("GET", base, undefined, visitor);

export const getDevGame = (slug: string, visitor: VisitorContext) => apiSend<DevGame>("GET", game(slug), undefined, visitor);

/** Uploads one achievement icon for the game. The API re-creates it as square WebP files and answers
 *  its key, which the draft then uses; the same image always gets the same key.
**/
export const uploadAchievementIcon = (slug: string, content: ArrayBuffer, visitor: VisitorContext) =>
  apiUpload<{ key: string } & AchievementIconUrls>(`${game(slug)}/achievement-icons?rightsConfirmed=true`, content, visitor);

// One change in the portal; the API validates every one again.
export type DevOperation =
  | { op: "details"; details: DevGameDetails }
  | { op: "save_draft"; achievements: AchievementInput[] }
  | { op: "discard_draft" }
  | { op: "submit_draft"; requestPublication: boolean }
  | { op: "add_build"; platform: string; arch: string; sha256: string; label: string }
  | { op: "update_build"; buildId: string; platform: string; arch: string; label: string }
  | { op: "retire_build"; buildId: string }
  | { op: "restore_build"; buildId: string }
  | { op: "delete_build"; buildId: string }
  | { op: "toggles"; toggles: DevToggle[] }
  | { op: "mods"; mods: DevMod[] }
  | { op: "presence_templates"; templates: DevPresenceTemplate[] }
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
      return apiSend("POST", `${path}/set/draft/submit`, { requestPublication: operation.requestPublication }, visitor);
    case "add_build": {
      const { platform, arch, sha256, label } = operation;
      return apiSend("POST", `${path}/builds`, { platform, arch, sha256, label }, visitor);
    }
    case "update_build": {
      const { platform, arch, label } = operation;
      return apiSend("PUT", `${path}/builds/${encodeURIComponent(operation.buildId)}`, { platform, arch, label }, visitor);
    }
    case "retire_build":
      return apiSend("POST", `${path}/builds/${encodeURIComponent(operation.buildId)}/retire`, undefined, visitor);
    case "restore_build":
      return apiSend("POST", `${path}/builds/${encodeURIComponent(operation.buildId)}/restore`, undefined, visitor);
    case "delete_build":
      return apiSend("DELETE", `${path}/builds/${encodeURIComponent(operation.buildId)}`, undefined, visitor);
    case "toggles":
      return apiSend("PUT", `${path}/toggles`, { toggles: operation.toggles }, visitor);
    case "mods":
      return apiSend("PUT", `${path}/mods`, { mods: operation.mods }, visitor);
    case "presence_templates":
      return apiSend("PUT", `${path}/presence-templates`, { templates: operation.templates }, visitor);
    case "issue_key":
      return apiSend<{ keyId: string; key: string }>("POST", `${path}/keys`, undefined, visitor);
    case "retire_key":
      return apiSend("POST", `${path}/keys/${encodeURIComponent(operation.keyId)}/retire`, undefined, visitor);
  }
}
