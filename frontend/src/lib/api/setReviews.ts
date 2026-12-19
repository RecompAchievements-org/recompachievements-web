import "server-only";
import { apiSend, type ApiResult, type VisitorContext } from "./client";
import type { AchievementInput } from "./dev";
import type { AchievementIconUrls } from "./games";

/** Review of achievement set drafts, for staff. Everything answers 404 to anyone else; every call
 *  is per visitor and never cached.
**/

export type SetReviewDecision = "approved" | "approved_preview" | "returned";

export interface SetReviewQueueItem {
  slug: string;
  title: string;
  setStatus: string;
  revision: number;
  liveCount: number;
  draftCount: number;
  submittedBy: string | null;
  submittedAt: string;
  publicationRequested: boolean;
  canReview: boolean;
}

export interface SetReviewEntry {
  id: string;
  gameSlug: string | null;
  gameTitle: string | null;
  reviewerUsername: string | null;
  decision: SetReviewDecision;
  note: string | null;
  revision: number;
  achievementCount: number;
  createdAt: string;
}

export interface SetReview {
  slug: string;
  title: string;
  originalGame: string;
  setStatus: string;
  revision: number;
  live: AchievementInput[];
  draft: {
    status: string;
    achievements: AchievementInput[];
    submittedBy: string | null;
    submittedAt: string | null;
    publicationRequested: boolean;
  } | null;
  developers: string[];
  hasVerifiedBuild: boolean;
  canReview: boolean;
  history: SetReviewEntry[];
  // The URLs of every icon the live set and the draft use, by key.
  icons: Record<string, AchievementIconUrls>;
}

const base = "/api/v1/moderation/set-reviews";
const name = encodeURIComponent;

export const getSetReviews = (visitor: VisitorContext) =>
  apiSend<{ pending: SetReviewQueueItem[]; recent: SetReviewEntry[] }>("GET", base, undefined, visitor);

export const getSetReview = (slug: string, visitor: VisitorContext) => apiSend<SetReview>("GET", `${base}/${name(slug)}`, undefined, visitor);

/** An approval publishes the set, or with `preview` keeps it a preview (only before it's first
 *  published). A preview set is published only when its developers requested it and the game has a
 *  verified build.
**/
export type SetReviewOperation = { op: "approve"; slug: string; note: string | null; preview: boolean } | { op: "return"; slug: string; note: string };

export function runSetReview(operation: SetReviewOperation, visitor: VisitorContext): Promise<ApiResult<unknown>> {
  const body = operation.op === "approve" ? { note: operation.note, preview: operation.preview } : { note: operation.note };
  return apiSend("POST", `${base}/${name(operation.slug)}/${operation.op}`, body, visitor);
}
