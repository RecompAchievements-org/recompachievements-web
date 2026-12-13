"use server";

import { refresh, updateTag } from "next/cache";
import { redirect } from "next/navigation";
import { isLocale, localizePath } from "@/i18n/config";
import { artModes, originalPlatforms, runAdminOperation, searchAdminUsers, type AdminOperation, type AdminUser, type ArtImage, type ArtMode } from "@/lib/api/admin";
import { gamePlatforms, type GamePlatform } from "@/lib/api/dev";
import { usernamePattern } from "@/lib/auth/forms";
import { isBadgeKey } from "@/lib/badges";
import { readCredits } from "@/lib/creditForm";
import { visitor } from "@/lib/auth/session";

// Problem codes the admin API returns, plus the website's own outcomes.
export type AdminError =
  | "invalid"
  | "slug_taken"
  | "user_not_found"
  | "already_developer"
  | "key_retired"
  | "set_not_published"
  | "already_ready"
  | "no_verified_build"
  | "not_ready"
  | "badge_not_grantable"
  | "badge_held"
  | "badge_not_held"
  | "not_found"
  | "rateLimited"
  | "unavailable";

export type AdminState = { status: "idle" } | { status: "done" } | { status: "error"; error: AdminError; fields: string[] };

const apiCodes: readonly AdminError[] = [
  "slug_taken",
  "user_not_found",
  "already_developer",
  "key_retired",
  "set_not_published",
  "already_ready",
  "no_verified_build",
  "not_ready",
  "badge_not_grantable",
  "badge_held",
  "badge_not_held",
];
// Changes that show on the public game pages, the home page, or both.
const publicGameOps: readonly AdminOperation["op"][] = ["create_game", "update_game", "release_game", "withdraw_game", "add_developer", "remove_developer"];
const slugPattern = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const keyIdPattern = /^[0-9a-f]{16}$/;

const text = (formData: FormData, field: string) => String(formData.get(field) ?? "").trim();
const optional = (value: string) => (value === "" ? null : value);

// An image is sent only when all three parts are filled; the API checks the hosts.
function readImage(formData: FormData, prefix: string): ArtImage | null {
  const url = text(formData, `${prefix}Url`);
  const sourceUrl = text(formData, `${prefix}SourceUrl`);
  const author = text(formData, `${prefix}Author`);
  return url && sourceUrl && author ? { url, sourceUrl, author } : null;
}

// Badge changes name an account and a badge instead of a game.
function readBadgeOperation(formData: FormData, op: "grant_badge" | "revoke_badge"): AdminOperation | null {
  const username = text(formData, "username");
  const key = text(formData, "key");
  const reason = text(formData, "reason");
  if (!usernamePattern.test(username) || !isBadgeKey(key)) return null;
  return reason && reason.length <= 500 ? { op, username, key, reason } : null;
}

function readOperation(formData: FormData): AdminOperation | null {
  const op = text(formData, "op");
  if (op === "grant_badge" || op === "revoke_badge") return readBadgeOperation(formData, op);
  const slug = text(formData, "slug");
  if (!slugPattern.test(slug) || slug.length > 64) return null;
  const reason = text(formData, "reason");

  switch (text(formData, "op")) {
    case "create_game":
      return {
        op: "create_game",
        slug,
        title: text(formData, "title"),
        originalPlatform: text(formData, "originalPlatform"),
        originalGame: text(formData, "originalGame"),
        platforms: formData.getAll("platforms").map(String).filter((p): p is GamePlatform => gamePlatforms.includes(p as GamePlatform)),
        summary: { en: text(formData, "summaryEn"), es: optional(text(formData, "summaryEs")), pt: optional(text(formData, "summaryPt")) },
      };
    case "update_game": {
      const artMode = text(formData, "artMode") as ArtMode;
      const displayOrder = Number(text(formData, "displayOrder"));
      if (!artModes.includes(artMode) || !Number.isInteger(displayOrder) || !originalPlatforms.includes(text(formData, "originalPlatform") as never)) return null;
      const custom = artMode === "custom";
      return {
        op: "update_game",
        slug,
        title: text(formData, "title"),
        originalPlatform: text(formData, "originalPlatform"),
        originalGame: text(formData, "originalGame"),
        featured: formData.get("featured") === "on",
        displayOrder,
        artMode,
        cover: custom ? readImage(formData, "cover") : null,
        hero: custom ? readImage(formData, "hero") : null,
        icon: custom ? readImage(formData, "icon") : null,
        credits: readCredits(formData),
      };
    }
    case "release_game":
    case "withdraw_game":
      return { op: text(formData, "op") as "release_game" | "withdraw_game", slug };
    case "add_developer": {
      const username = text(formData, "username");
      return usernamePattern.test(username) ? { op: "add_developer", slug, username } : null;
    }
    case "remove_developer": {
      const username = text(formData, "username");
      return usernamePattern.test(username) && reason && reason.length <= 500 ? { op: "remove_developer", slug, username, reason } : null;
    }
    case "retire_key": {
      const keyId = text(formData, "keyId");
      return keyIdPattern.test(keyId) && reason && reason.length <= 500 ? { op: "retire_key", slug, keyId, reason } : null;
    }
    default:
      return null;
  }
}

// Every permission is checked by the API, for the signed-in account's current role.
export async function adminAction(_previous: AdminState, formData: FormData): Promise<AdminState> {
  const operation = readOperation(formData);
  if (!operation) return { status: "error", error: "invalid", fields: [] };

  let state: AdminState;
  try {
    const result = await runAdminOperation(operation, await visitor());
    if (result.ok) {
      state = { status: "done" };
    } else {
      const code = result.problem?.code as AdminError | undefined;
      const error: AdminError =
        result.status === 429 ? "rateLimited"
        : code && apiCodes.includes(code) ? code
        : result.status === 400 ? "invalid"
        : result.status === 404 ? "not_found"
        : "unavailable";
      state = { status: "error", error, fields: Object.keys(result.problem?.errors ?? {}).slice(0, 50) };
    }
  } catch (error) {
    console.error("An admin change failed", error);
    return { status: "error", error: "unavailable", fields: [] };
  }

  if (state.status !== "done") return state;
  if (publicGameOps.includes(operation.op) && "slug" in operation) {
    updateTag("games");
    updateTag(`game:${operation.slug}`);
  }
  if (operation.op === "create_game") {
    const raw = text(formData, "locale");
    redirect(localizePath(isLocale(raw) ? raw : "en", `/admin/games/${operation.slug}`));
  }
  refresh();
  return state;
}

// Accounts whose username starts with the query, for the add-developer search.
export async function searchUsersAction(query: string): Promise<AdminUser[]> {
  const trimmed = query.trim();
  if (trimmed.length < 2 || trimmed.length > 24 || !/^[A-Za-z0-9_-]+$/.test(trimmed)) return [];
  try {
    const result = await searchAdminUsers(trimmed, await visitor());
    return result.ok ? result.data : [];
  } catch {
    return [];
  }
}
