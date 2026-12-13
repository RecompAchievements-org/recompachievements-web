"use server";

import { refresh, updateTag } from "next/cache";
import { runSetReview, type SetReviewOperation } from "@/lib/api/setReviews";
import { visitor } from "@/lib/auth/session";

// Problem codes the set review API returns, plus the website's own outcomes.
export type SetReviewError =
  | "invalid"
  | "review_forbidden"
  | "not_in_review"
  | "draft_invalid"
  | "published_achievement_removed"
  | "set_published"
  | "publication_not_requested"
  | "no_verified_build"
  | "not_found"
  | "rateLimited"
  | "unavailable";

export type SetReviewState = { status: "idle" } | { status: "done" } | { status: "error"; error: SetReviewError; fields: string[] };

const apiCodes: readonly SetReviewError[] = ["review_forbidden", "not_in_review", "draft_invalid", "published_achievement_removed", "set_published", "publication_not_requested", "no_verified_build"];
const slugPattern = /^[a-z0-9]+(-[a-z0-9]+)*$/;

function readOperation(formData: FormData): SetReviewOperation | null {
  const slug = String(formData.get("slug") ?? "");
  const note = String(formData.get("reason") ?? "").trim();
  if (!slugPattern.test(slug) || slug.length > 64 || note.length > 1000) return null;

  switch (String(formData.get("op") ?? "")) {
    case "approve":
    case "approve_preview":
      return { op: "approve", slug, note: note || null, preview: formData.get("op") === "approve_preview" };
    case "return":
      return note ? { op: "return", slug, note } : null;
    default:
      return null;
  }
}

// Who may review is decided by the API, for the signed-in staff member.
export async function setReviewAction(_previous: SetReviewState, formData: FormData): Promise<SetReviewState> {
  const operation = readOperation(formData);
  if (!operation) return { status: "error", error: "invalid", fields: [] };

  let state: SetReviewState;
  try {
    const result = await runSetReview(operation, await visitor());
    if (result.ok) {
      state = { status: "done" };
    } else {
      const code = result.problem?.code as SetReviewError | undefined;
      const error: SetReviewError =
        result.status === 429 ? "rateLimited"
        : code && apiCodes.includes(code) ? code
        : result.status === 400 ? "invalid"
        : result.status === 404 ? "not_found"
        : "unavailable";
      state = { status: "error", error, fields: Object.keys(result.problem?.errors ?? {}).slice(0, 50) };
    }
  } catch (error) {
    console.error("A set review failed", error);
    return { status: "error", error: "unavailable", fields: [] };
  }

  if (state.status !== "done") return state;
  // An approved set, published or as a preview, shows on the public game pages at once.
  if (operation.op === "approve") {
    updateTag("games");
    updateTag(`game:${operation.slug}`);
  }
  refresh();
  return state;
}
