"use server";

import { redirect } from "next/navigation";
import { isLocale, localizePath, type Locale } from "@/i18n/config";
import { decideDeviceLink, linkErrorOf, normalizeUserCode, type LinkDecision, type LinkError } from "@/lib/api/deviceLinks";
import { setPendingLinkCode, visitor } from "@/lib/auth/session";

export type LinkDecisionState = { status: "idle" } | { status: "approved" | "denied" } | { status: "error"; error: LinkError };

function localeFrom(formData: FormData): Locale {
  const raw = String(formData.get("locale") ?? "");
  return isLocale(raw) ? raw : "en";
}

// Keeps the code while the visitor signs in, so signing in brings them back to approve it.
export async function signInToLinkAction(formData: FormData): Promise<void> {
  const code = normalizeUserCode(String(formData.get("code") ?? ""));
  if (code) await setPendingLinkCode(code);
  redirect(localizePath(localeFrom(formData), "/sign-in"));
}

// Approves or denies the link for the signed-in account; the API decides whether it still can.
export async function decideLinkAction(_previous: LinkDecisionState, formData: FormData): Promise<LinkDecisionState> {
  const code = normalizeUserCode(String(formData.get("code") ?? ""));
  const raw = String(formData.get("decision") ?? "");
  if (!code || (raw !== "approve" && raw !== "deny")) return { status: "error", error: "link_invalid" };
  const decision: LinkDecision = raw;

  try {
    const result = await decideDeviceLink(code, decision, await visitor());
    if (result.ok) return { status: decision === "approve" ? "approved" : "denied" };
    return { status: "error", error: linkErrorOf(result) };
  } catch (error) {
    console.error("Deciding a device link failed", error);
    return { status: "error", error: "unavailable" };
  }
}
