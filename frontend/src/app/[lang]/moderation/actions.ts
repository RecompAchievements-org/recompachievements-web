"use server";

import { refresh, updateTag } from "next/cache";
import { redirect } from "next/navigation";
import { isLocale, localizePath } from "@/i18n/config";
import { runModeration, type MedalChange, type ModerationOperation, type UserRole } from "@/lib/api/moderation";
import { errorFrom, usernamePattern, type AuthError } from "@/lib/auth/forms";
import { visitor } from "@/lib/auth/session";

export type ModerationState =
  | { status: "idle" }
  | { status: "done"; cachePurged: boolean; heldWithoutEvidence: boolean; medal: MedalChange | null }
  | { status: "error"; error: AuthError };

const idPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const roles: readonly UserRole[] = ["player", "moderator", "admin"];
const slugPattern = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const apiKeyNamePattern = /^[A-Z0-9]+(_[A-Z0-9]+)*$/;
const maxApiKeyNames = 300;

function readOperation(formData: FormData): ModerationOperation | null {
  const op = String(formData.get("op") ?? "");
  const reason = String(formData.get("reason") ?? "").trim();
  const username = String(formData.get("username") ?? "");
  const rawReport = String(formData.get("reportId") ?? "");
  const reportId = rawReport && idPattern.test(rawReport) ? rawReport : null;
  if (!reason || reason.length > 500 || (rawReport && !reportId)) return null;

  switch (op) {
    case "resolve":
    case "dismiss":
      return reportId ? { op, reportId, reason } : null;
    case "remove_comment": {
      const commentId = String(formData.get("commentId") ?? "");
      return idPattern.test(commentId) ? { op, commentId, reason, reportId } : null;
    }
    case "remove_photo":
    case "legal_hold":
    case "disable":
      return usernamePattern.test(username) ? { op, username, reason, reportId } : null;
    case "mute": {
      const days = Number(formData.get("days"));
      return usernamePattern.test(username) && Number.isInteger(days) && days >= 1 && days <= 365 ? { op, username, reason, days, reportId } : null;
    }
    case "unmute":
    case "enable":
      return usernamePattern.test(username) ? { op, username, reason } : null;
    case "role": {
      const role = String(formData.get("role") ?? "") as UserRole;
      return usernamePattern.test(username) && roles.includes(role) ? { op, username, reason, role } : null;
    }
    case "remove_unlocks":
      return readUnlockRemoval(formData, username, reason, reportId);
    case "restore_unlock": {
      const slug = String(formData.get("slug") ?? "");
      const removalId = String(formData.get("removalId") ?? "");
      return usernamePattern.test(username) && slugPattern.test(slug) && idPattern.test(removalId) ? { op, username, slug, removalId, reason, reportId } : null;
    }
    case "block_game":
    case "unblock_game": {
      const slug = String(formData.get("slug") ?? "");
      return usernamePattern.test(username) && slugPattern.test(slug) ? { op, username, slug, reason, reportId } : null;
    }
    case "remove_achievement_icon": {
      const slug = String(formData.get("slug") ?? "");
      const apiKeyName = String(formData.get("apiKeyName") ?? "");
      return slugPattern.test(slug) && apiKeyNamePattern.test(apiKeyName) ? { op, slug, apiKeyName, reason } : null;
    }
    default:
      return null;
  }
}

// Which unlocks to remove or make softcore: the checked achievements, one session's, or all of the game's.
function readUnlockRemoval(formData: FormData, username: string, reason: string, reportId: string | null): ModerationOperation | null {
  const slug = String(formData.get("slug") ?? "");
  const mode = String(formData.get("mode") ?? "");
  if (!usernamePattern.test(username) || !slugPattern.test(slug) || (mode !== "remove" && mode !== "downgrade")) return null;

  let scope: Extract<ModerationOperation, { op: "remove_unlocks" }>["scope"];
  switch (String(formData.get("scope") ?? "")) {
    case "selected": {
      const apiKeyNames = formData.getAll("apiKeyNames").map(String);
      if (apiKeyNames.length === 0 || apiKeyNames.length > maxApiKeyNames || !apiKeyNames.every((key) => apiKeyNamePattern.test(key))) return null;
      scope = { apiKeyNames };
      break;
    }
    case "session": {
      const sessionId = String(formData.get("sessionId") ?? "");
      if (!idPattern.test(sessionId)) return null;
      scope = { sessionId };
      break;
    }
    case "all":
      scope = { all: true };
      break;
    default:
      return null;
  }

  return { op: "remove_unlocks", username, slug, mode, scope, blockGame: formData.get("blockGame") === "on", reason, reportId };
}

// Who may do what is decided by the API, using the signed-in staff member's current role.
export async function moderationAction(_previous: ModerationState, formData: FormData): Promise<ModerationState> {
  const operation = readOperation(formData);
  if (!operation) return { status: "error", error: "invalid" };

  let state: ModerationState;
  try {
    const result = await runModeration(operation, await visitor());
    state = result.ok
      ? { status: "done", cachePurged: result.data.cachePurged, heldWithoutEvidence: result.data.status === "held_without_evidence", medal: result.data.medal ?? null }
      : { status: "error", error: errorFrom(result) };
  } catch (error) {
    console.error("A moderation action failed", error);
    return { status: "error", error: "unavailable" };
  }

  if (state.status !== "done") return state;
  // A removed icon leaves the cached game pages at once.
  if (operation.op === "remove_achievement_icon") {
    updateTag("games");
    updateTag(`game:${operation.slug}`);
  }
  refresh();
  return state;
}

export async function findUserAction(formData: FormData): Promise<void> {
  const raw = String(formData.get("locale") ?? "");
  const locale = isLocale(raw) ? raw : "en";
  const username = String(formData.get("username") ?? "").trim();
  redirect(localizePath(locale, usernamePattern.test(username) ? `/moderation/users/${username}` : "/moderation"));
}
