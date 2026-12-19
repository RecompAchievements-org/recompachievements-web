"use server";

import { refresh } from "next/cache";
import { redirect } from "next/navigation";
import { isLocale, localizePath, type Locale } from "@/i18n/config";
import { addEmail, deletePhoto, disconnectPlatform, forgotPassword, isPlatform, setEmailPreferences, setFeaturedBadges, setFeaturedMedals, setPresenceVisibility, signOut, uploadPhoto } from "@/lib/api/accounts";
import { bannerBadgeLimit, isBadgeKey, photoBadgeLimit } from "@/lib/badges";
import { revokeConnectedGame } from "@/lib/api/deviceLinks";
import { checkEmail, errorFrom, type AuthError, type FieldError } from "@/lib/auth/forms";
import { clearEmailOffer, clearSession, getCurrentAccount, visitor } from "@/lib/auth/session";
import { medalFeaturedLimit, medalTiers, type MedalTier } from "@/lib/medals";

export type AddEmailState =
  | { status: "idle" }
  | { status: "sent"; email: string }
  | { status: "error"; error: AuthError; email: string; fieldError: FieldError | null };

export type PasswordLinkState = { status: "idle" | "sent" } | { status: "error"; error: AuthError };

function localeFrom(formData: FormData): Locale {
  const raw = String(formData.get("locale") ?? "");
  return isLocale(raw) ? raw : "en";
}

// Starts our own email confirmation for an account without a confirmed email (also used to accept a platform's email offer).
export async function addEmailAction(_previous: AddEmailState, formData: FormData): Promise<AddEmailState> {
  const email = String(formData.get("email") ?? "").trim();
  const fieldError = checkEmail(email);
  if (fieldError) return { status: "error", error: "invalid", email, fieldError };

  try {
    const result = await addEmail(email, localeFrom(formData), await visitor());
    if (!result.ok) return { status: "error", error: errorFrom(result), email, fieldError: null };
    await clearEmailOffer();
    return { status: "sent", email };
  } catch (error) {
    console.error("Adding an email failed", error);
    return { status: "error", error: "unavailable", email, fieldError: null };
  }
}

export async function dismissEmailOffer(formData: FormData): Promise<void> {
  await clearEmailOffer();
  redirect(localizePath(localeFrom(formData), "/account/settings"));
}

// Sends the set-password link to the account's own confirmed email.
export async function sendPasswordLink(_previous: PasswordLinkState, formData: FormData): Promise<PasswordLinkState> {
  const account = await getCurrentAccount();
  if (!account) return { status: "error", error: "not_signed_in" };
  if (!account.email || !account.emailConfirmed) return { status: "error", error: "invalid" };

  try {
    const result = await forgotPassword(account.email, localeFrom(formData), await visitor());
    return result.ok ? { status: "sent" } : { status: "error", error: errorFrom(result) };
  } catch (error) {
    console.error("Sending a password link failed", error);
    return { status: "error", error: "unavailable" };
  }
}

const maxPhotoBytes = 1_000_000;

// The API decodes and re-creates the image and decides whether this account may upload.
export async function uploadPhotoAction(formData: FormData): Promise<AuthError | null> {
  const photo = formData.get("photo");
  if (!(photo instanceof File) || photo.size === 0 || photo.size > maxPhotoBytes) return "photo_invalid";
  if (formData.get("rights") !== "true") return "photo_rights_required";

  try {
    const result = await uploadPhoto(await photo.arrayBuffer(), await visitor());
    if (!result.ok) return errorFrom(result);
  } catch (error) {
    console.error("Uploading a profile photo failed", error);
    return "unavailable";
  }

  refresh();
  return null;
}

export async function deletePhotoAction(): Promise<AuthError | null> {
  try {
    const result = await deletePhoto(await visitor());
    if (!result.ok) return errorFrom(result);
  } catch (error) {
    console.error("Deleting a profile photo failed", error);
    return "unavailable";
  }

  refresh();
  return null;
}

export async function disconnectAction(formData: FormData): Promise<void> {
  const platform = String(formData.get("platform") ?? "");
  const settings = localizePath(localeFrom(formData), "/account/settings");
  if (!isPlatform(platform)) redirect(settings);

  let error: AuthError | null = null;
  try {
    const result = await disconnectPlatform(platform, await visitor());
    if (!result.ok) error = errorFrom(result);
  } catch (caught) {
    console.error("Disconnecting a platform failed", caught);
    error = "unavailable";
  }

  redirect(error ? `${settings}?error=${error}` : settings);
}

// Saves the optional email choices; an unchecked box isn't sent, so its absence means off.
export async function emailPreferencesAction(formData: FormData): Promise<void> {
  const settings = localizePath(localeFrom(formData), "/account/settings");

  let error: AuthError | null = null;
  try {
    const result = await setEmailPreferences(formData.get("wallComments") === "on", await visitor());
    if (!result.ok) error = errorFrom(result);
  } catch (caught) {
    console.error("Saving email preferences failed", caught);
    error = "unavailable";
  }

  redirect(error ? `${settings}?error=${error}` : settings);
}

// Saves whether the profile and the home page show what the player is playing; unchecked means hidden.
export async function presenceVisibilityAction(formData: FormData): Promise<void> {
  const settings = localizePath(localeFrom(formData), "/account/settings");

  let error: AuthError | null = null;
  try {
    const result = await setPresenceVisibility(formData.get("showPresence") === "on", await visitor());
    if (!result.ok) error = errorFrom(result);
  } catch (caught) {
    console.error("Saving presence visibility failed", caught);
    error = "unavailable";
  }

  redirect(error ? `${settings}?error=${error}` : settings);
}

export type FeaturedBadgesState = { status: "idle" | "saved" } | { status: "error"; error: AuthError };

// The chosen keys, in order; the API checks again that the player holds each one.
function readBadgeKeys(formData: FormData, field: string, limit: number): string[] | null {
  const keys = formData.getAll(field).map(String);
  const valid = keys.length <= limit && new Set(keys).size === keys.length && keys.every(isBadgeKey);
  return valid ? keys : null;
}

export async function featuredBadgesAction(_previous: FeaturedBadgesState, formData: FormData): Promise<FeaturedBadgesState> {
  const banner = readBadgeKeys(formData, "banner", bannerBadgeLimit);
  const photo = readBadgeKeys(formData, "photo", photoBadgeLimit);
  if (!banner || !photo) return { status: "error", error: "badges_invalid" };

  try {
    const result = await setFeaturedBadges(banner, photo, await visitor());
    if (!result.ok) return { status: "error", error: errorFrom(result) };
  } catch (caught) {
    console.error("Saving featured badges failed", caught);
    return { status: "error", error: "unavailable" };
  }

  refresh();
  return { status: "saved" };
}

export type FeaturedMedalsState = { status: "idle" | "saved" } | { status: "error"; error: AuthError };

const slugPattern = /^[a-z0-9]+(-[a-z0-9]+)*$/;

// The chosen game slugs for each tier, in order; the API checks again that the player holds each medal.
export async function featuredMedalsAction(_previous: FeaturedMedalsState, formData: FormData): Promise<FeaturedMedalsState> {
  const featured = {} as Record<MedalTier, string[]>;
  for (const tier of medalTiers) {
    const slugs = formData.getAll(tier).map(String);
    if (slugs.length > medalFeaturedLimit[tier] || new Set(slugs).size !== slugs.length || !slugs.every((slug) => slugPattern.test(slug))) {
      return { status: "error", error: "medals_invalid" };
    }
    featured[tier] = slugs;
  }

  try {
    const result = await setFeaturedMedals(featured, await visitor());
    if (!result.ok) return { status: "error", error: errorFrom(result) };
  } catch (caught) {
    console.error("Saving featured medals failed", caught);
    return { status: "error", error: "unavailable" };
  }

  refresh();
  return { status: "saved" };
}

const idPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// Signs a linked game out on its device. One that's already gone simply disappears from the list.
export async function revokeGameAction(formData: FormData): Promise<void> {
  const id = String(formData.get("id") ?? "");
  const settings = localizePath(localeFrom(formData), "/account/settings");
  if (!idPattern.test(id)) redirect(settings);

  let error: AuthError | null = null;
  try {
    const result = await revokeConnectedGame(id, await visitor());
    if (!result.ok && result.status !== 404) error = errorFrom(result);
  } catch (caught) {
    console.error("Disconnecting a game failed", caught);
    error = "unavailable";
  }

  redirect(error ? `${settings}?error=${error}` : settings);
}

export async function signOutAction(formData: FormData): Promise<void> {
  try {
    await signOut(await visitor());
  } catch (error) {
    // The cookie is removed anyway; the API session then simply expires.
    console.error("Signing out failed", error);
  }
  await clearSession();
  redirect(localizePath(localeFrom(formData), "/"));
}
