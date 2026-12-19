"use server";

import { refresh, updateTag } from "next/cache";
import { iconKeyPattern, maxIconBytes } from "@/lib/achievementIcons";
import { achievementKinds, rarityTiers } from "@/lib/achievementVocabulary";
import {
  buildArchs,
  buildPlatforms,
  gamePlatforms,
  runDevOperation,
  toggleClassifications,
  uploadAchievementIcon,
  type AchievementInput,
  type DevOperation,
  type DevPresenceTemplate,
  type DevToggle,
  type GamePlatform,
  type LocalizedText,
} from "@/lib/api/dev";
import { visitor } from "@/lib/auth/session";
import { readCredits } from "@/lib/creditForm";

// Problem codes the portal's API returns, plus the website's own outcomes.
export type DevError =
  | "invalid"
  | "draft_in_review"
  | "published_achievement_removed"
  | "no_draft"
  | "no_verified_build"
  | "already_published"
  | "build_exists"
  | "build_in_use"
  | "last_verified_build"
  | "too_many_keys"
  | "keys_unavailable"
  | "icon_invalid"
  | "not_found"
  | "rateLimited"
  | "unavailable";

/** A finished change. A newly issued game key is the one secret an action ever returns: the
 *  developer must copy it now, because the platform keeps it only encrypted and never shows it again.
**/
export type DevState =
  | { status: "idle" }
  | { status: "done"; issuedKey: { keyId: string; key: string } | null }
  | { status: "error"; error: DevError; fields: string[] };

const apiCodes: readonly DevError[] = ["draft_in_review", "published_achievement_removed", "no_draft", "no_verified_build", "already_published", "build_exists", "build_in_use", "last_verified_build", "too_many_keys", "keys_unavailable", "icon_invalid"];
const slugPattern = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const idPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const keyIdPattern = /^[0-9a-f]{16}$/;
const maxAchievements = 300;
const maxToggles = 100;
const maxMods = 200;
const maxPresenceTemplates = 100;

const text = (formData: FormData, name: string) => String(formData.get(name) ?? "").trim();
const optional = (value: string) => (value === "" ? null : value);
const isString = (value: unknown): value is string => typeof value === "string";

function readJson(formData: FormData, name: string): unknown {
  try {
    return JSON.parse(String(formData.get(name) ?? ""));
  } catch {
    return null;
  }
}

function readLocalized(value: unknown): LocalizedText | null {
  if (typeof value !== "object" || value === null) return null;
  const { en, es, pt } = value as Record<string, unknown>;
  if (!isString(en) || (es != null && !isString(es)) || (pt != null && !isString(pt))) return null;
  return { en: en.trim(), es: optional((es ?? "").trim()), pt: optional((pt ?? "").trim()) };
}

function readAchievements(value: unknown): AchievementInput[] | null {
  if (!Array.isArray(value) || value.length === 0 || value.length > maxAchievements) return null;
  const achievements: AchievementInput[] = [];
  for (const item of value) {
    if (typeof item !== "object" || item === null) return null;
    const raw = item as Record<string, unknown>;
    const title = readLocalized(raw.title);
    const description = readLocalized(raw.description);
    const step = raw.progressionStep;
    const iconKey = raw.iconKey ?? null;
    if (
      !isString(raw.apiKeyName) ||
      !title ||
      !description ||
      !Number.isInteger(raw.points) ||
      !rarityTiers.includes(raw.rarityTier as never) ||
      !achievementKinds.includes(raw.kind as never) ||
      (step !== null && !Number.isInteger(step)) ||
      (iconKey !== null && !(isString(iconKey) && iconKeyPattern.test(iconKey)))
    ) {
      return null;
    }
    achievements.push({
      apiKeyName: raw.apiKeyName.trim(),
      title,
      description,
      points: raw.points as number,
      rarityTier: raw.rarityTier as AchievementInput["rarityTier"],
      kind: raw.kind as AchievementInput["kind"],
      progressionStep: step as number | null,
      iconKey: iconKey as string | null,
    });
  }
  return achievements;
}

function readToggles(value: unknown): DevToggle[] | null {
  if (!Array.isArray(value) || value.length > maxToggles) return null;
  const toggles = value.map((item) => item as Record<string, unknown>);
  return toggles.every((t) => isString(t?.key) && toggleClassifications.includes(t.classification as never))
    ? toggles.map((t) => ({ key: String(t.key).trim(), classification: t.classification as DevToggle["classification"] }))
    : null;
}

function readMods(value: unknown) {
  if (!Array.isArray(value) || value.length > maxMods) return null;
  const mods = value.map((item) => item as Record<string, unknown>);
  return mods.every((m) => isString(m?.modId) && isString(m.version))
    ? mods.map((m) => ({ modId: String(m.modId).trim(), version: String(m.version).trim() }))
    : null;
}

function readPresenceTemplates(value: unknown): DevPresenceTemplate[] | null {
  if (!Array.isArray(value) || value.length > maxPresenceTemplates) return null;
  const templates = value.map((item) => item as Record<string, unknown>);
  const read = templates.map((t) => ({ key: isString(t?.key) ? t.key.trim() : null, text: readLocalized(t?.text) }));
  return read.every((t) => t.key !== null && t.text !== null) ? read.map((t) => ({ key: t.key!, text: t.text! })) : null;
}

function readOperation(formData: FormData): DevOperation | null {
  switch (text(formData, "op")) {
    case "details": {
      const steamGridDbId = text(formData, "steamGridDbId");
      const releasedAt = text(formData, "releasedAt");
      const id = Number(steamGridDbId);
      if ((steamGridDbId && !Number.isInteger(id)) || (releasedAt && !/^\d{4}-\d{2}-\d{2}$/.test(releasedAt))) return null;
      return {
        op: "details",
        details: {
          summary: { en: text(formData, "summaryEn"), es: optional(text(formData, "summaryEs")), pt: optional(text(formData, "summaryPt")) },
          platforms: formData.getAll("platforms").map(String).filter((p): p is GamePlatform => gamePlatforms.includes(p as GamePlatform)),
          repoUrl: optional(text(formData, "repoUrl")),
          license: optional(text(formData, "license")),
          latestVersion: optional(text(formData, "latestVersion")),
          releasedAt: optional(releasedAt),
          steamGridDbId: steamGridDbId ? id : null,
          credits: readCredits(formData),
        },
      };
    }
    case "save_draft": {
      const achievements = readAchievements(readJson(formData, "achievements"));
      return achievements ? { op: "save_draft", achievements } : null;
    }
    case "discard_draft":
      return { op: "discard_draft" };
    case "submit_draft":
    case "request_publication":
      return { op: "submit_draft", requestPublication: text(formData, "op") === "request_publication" };
    case "add_build": {
      const platform = text(formData, "platform");
      const arch = text(formData, "arch");
      const sha256 = text(formData, "sha256").toLowerCase();
      const label = text(formData, "label");
      return buildPlatforms.includes(platform as never) && buildArchs.includes(arch as never) && /^[0-9a-f]{64}$/.test(sha256) && label && label.length <= 64
        ? { op: "add_build", platform, arch, sha256, label }
        : null;
    }
    case "update_build": {
      const buildId = text(formData, "buildId");
      const platform = text(formData, "platform");
      const arch = text(formData, "arch");
      const label = text(formData, "label");
      return idPattern.test(buildId) && buildPlatforms.includes(platform as never) && buildArchs.includes(arch as never) && label && label.length <= 64
        ? { op: "update_build", buildId, platform, arch, label }
        : null;
    }
    case "retire_build":
    case "restore_build":
    case "delete_build": {
      const buildId = text(formData, "buildId");
      return idPattern.test(buildId) ? { op: text(formData, "op") as "retire_build" | "restore_build" | "delete_build", buildId } : null;
    }
    case "toggles": {
      const toggles = readToggles(readJson(formData, "toggles"));
      return toggles ? { op: "toggles", toggles } : null;
    }
    case "mods": {
      const mods = readMods(readJson(formData, "mods"));
      return mods ? { op: "mods", mods } : null;
    }
    case "presence_templates": {
      const templates = readPresenceTemplates(readJson(formData, "templates"));
      return templates ? { op: "presence_templates", templates } : null;
    }
    case "issue_key":
      return { op: "issue_key" };
    case "retire_key": {
      const keyId = text(formData, "keyId");
      return keyIdPattern.test(keyId) ? { op: "retire_key", keyId } : null;
    }
    default:
      return null;
  }
}

// Who may change a game is decided by the API, for the signed-in account, on every request.
export async function devAction(_previous: DevState, formData: FormData): Promise<DevState> {
  const slug = text(formData, "slug");
  const operation = readOperation(formData);
  if (!slugPattern.test(slug) || !operation) return { status: "error", error: "invalid", fields: [] };

  let state: DevState;
  try {
    const result = await runDevOperation(slug, operation, await visitor());
    if (result.ok) {
      const issued = operation.op === "issue_key" ? (result.data as { keyId: string; key: string }) : null;
      state = { status: "done", issuedKey: issued ? { keyId: issued.keyId, key: issued.key } : null };
    } else {
      const code = result.problem?.code as DevError | undefined;
      const error: DevError =
        result.status === 429 ? "rateLimited"
        : code && apiCodes.includes(code) ? code
        : result.status === 400 ? "invalid"
        : result.status === 404 ? "not_found"
        : "unavailable";
      state = { status: "error", error, fields: Object.keys(result.problem?.errors ?? {}).slice(0, 50) };
    }
  } catch (error) {
    console.error("A developer portal change failed", error);
    return { status: "error", error: "unavailable", fields: [] };
  }

  if (state.status !== "done") return state;
  // New details change the public game pages at once; drafts only go live through review.
  if (operation.op === "details") {
    updateTag("games");
    updateTag(`game:${slug}`);
  }
  refresh();
  return state;
}

// Problem codes of an icon upload, plus the website's own outcomes.
export type IconUploadError = "icon_invalid" | "icon_rights_required" | "icon_removed" | "icons_limit" | "icons_unavailable" | "not_found" | "rateLimited" | "unavailable";

export type IconUploadResult = { ok: true; key: string; small: string; large: string } | { ok: false; error: IconUploadError };

const iconCodes: readonly IconUploadError[] = ["icon_invalid", "icon_rights_required", "icon_removed", "icons_limit", "icons_unavailable"];

/** Uploads one icon for the draft editor, which keeps the returned key in its rows until the
 *  developer saves the draft. The API decides who may upload and re-creates every image.
**/
export async function uploadAchievementIconAction(formData: FormData): Promise<IconUploadResult> {
  const slug = text(formData, "slug");
  const icon = formData.get("icon");
  if (!slugPattern.test(slug) || !(icon instanceof File) || icon.size === 0 || icon.size > maxIconBytes) return { ok: false, error: "icon_invalid" };
  if (formData.get("rights") !== "true") return { ok: false, error: "icon_rights_required" };

  try {
    const result = await uploadAchievementIcon(slug, await icon.arrayBuffer(), await visitor());
    if (result.ok) return { ok: true, key: result.data.key, small: result.data.small, large: result.data.large };
    const code = result.problem?.code as IconUploadError | undefined;
    const error: IconUploadError =
      result.status === 429 ? "rateLimited"
      : code && iconCodes.includes(code) ? code
      : result.status === 404 ? "not_found"
      : "unavailable";
    return { ok: false, error };
  } catch (error) {
    console.error("Uploading an achievement icon failed", error);
    return { ok: false, error: "unavailable" };
  }
}
