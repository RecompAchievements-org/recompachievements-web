import "server-only";
import { apiSend, type ApiResult, type VisitorContext } from "./client";
import type { AchievementInput } from "./dev";

/** Review of achievement set drafts, for staff. Everything answers 404 to anyone else; every call
 *  is per visitor and never cached.
**/

export type SetReviewDecision = "approved" | "returned";

export interface SetReviewQueueItem {
  slug: string;
  title: string;
  setStatus: string;
  revision: number;
  liveCount: number;
  draftCount: number;
  submittedBy: string | null;
  submittedAt: string;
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
  draft: { status: string; achievements: AchievementInput[]; submittedBy: string | null; submittedAt: string | null } | null;
  developers: string[];
  canReview: boolean;
  history: SetReviewEntry[];
}

const base = "/api/v1/moderation/set-reviews";
const name = encodeURIComponent;

export const getSetReviews = (visitor: VisitorContext) =>
  apiSend<{ pending: SetReviewQueueItem[]; recent: SetReviewEntry[] }>("GET", base, undefined, visitor);

export const getSetReview = (slug: string, visitor: VisitorContext) => apiSend<SetReview>("GET", `${base}/${name(slug)}`, undefined, visitor);

export type SetReviewOperation = { op: "approve"; slug: string; note: string | null } | { op: "return"; slug: string; note: string };

export function runSetReview(operation: SetReviewOperation, visitor: VisitorContext): Promise<ApiResult<unknown>> {
  return apiSend("POST", `${base}/${name(operation.slug)}/${operation.op}`, { note: operation.note }, visitor);
}
