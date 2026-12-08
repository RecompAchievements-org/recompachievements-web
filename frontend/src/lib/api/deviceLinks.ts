import "server-only";
import { apiSend, type ApiResult, type VisitorContext } from "./client";

/** The website's side of the device link (a game asks to be linked to the signed-in account) and
 *  the games linked to the account. Every call is per visitor and never cached.
**/

export interface DeviceLink {
  userCode: string;
  gameSlug: string;
  gameTitle: string;
  deviceName: string;
  expiresAt: string;
}

export interface ConnectedGame {
  id: string;
  gameSlug: string;
  gameTitle: string;
  deviceName: string;
  createdAt: string;
  lastUsedAt: string;
}

export type LinkDecision = "approve" | "deny";

// Problem codes the link endpoints return, plus the website's own outcomes.
export type LinkError = "link_invalid" | "link_expired" | "not_signed_in" | "rateLimited" | "unavailable";

const linkCodes: readonly LinkError[] = ["link_invalid", "link_expired", "not_signed_in"];

export function linkErrorOf(result: ApiResult<unknown>): LinkError {
  if (result.status === 429) return "rateLimited";
  const code = result.ok ? undefined : result.problem?.code;
  return code && linkCodes.includes(code as LinkError) ? (code as LinkError) : "unavailable";
}

// The code a game shows: 8 unambiguous consonants, typed in any case, with or without the dash.
const userCodePattern = /^[BCDFGHJKLMNPQRSTVWXZ]{4}-?[BCDFGHJKLMNPQRSTVWXZ]{4}$/;

export function normalizeUserCode(typed: string): string | null {
  const code = typed.trim().toUpperCase().replace(/\s+/g, "");
  if (!userCodePattern.test(code)) return null;
  const letters = code.replace("-", "");
  return `${letters.slice(0, 4)}-${letters.slice(4)}`;
}

export const getDeviceLink = (code: string, visitor: VisitorContext) =>
  apiSend<DeviceLink>("GET", `/api/v1/link/${encodeURIComponent(code)}`, undefined, visitor);

export const decideDeviceLink = (code: string, decision: LinkDecision, visitor: VisitorContext): Promise<ApiResult<unknown>> =>
  apiSend("POST", `/api/v1/link/${encodeURIComponent(code)}/${decision}`, undefined, visitor);

export const getConnectedGames = (visitor: VisitorContext) => apiSend<ConnectedGame[]>("GET", "/api/v1/auth/connected-games", undefined, visitor);

export const revokeConnectedGame = (id: string, visitor: VisitorContext): Promise<ApiResult<unknown>> =>
  apiSend("DELETE", `/api/v1/auth/connected-games/${encodeURIComponent(id)}`, undefined, visitor);
