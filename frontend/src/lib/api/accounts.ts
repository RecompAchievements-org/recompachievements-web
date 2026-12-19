import "server-only";
import { cacheLife } from "next/cache";
import type { Locale } from "@/i18n/config";
import type { Badge } from "@/lib/badges";
import { devMockPlayer, devPlayerPresence } from "@/lib/devtools/mocks";
import type { MedalTier } from "@/lib/medals";
import { apiGet, apiSend, apiUpload, type ApiResult, type VisitorContext } from "./client";
import type { UserRole } from "./moderation";
import type { PlayerPresence } from "./presence";
import type { ProgressGame } from "./progress";

export const platforms = ["discord", "github"] as const;
export type Platform = (typeof platforms)[number];

export function isPlatform(value: string): value is Platform {
  return (platforms as readonly string[]).includes(value);
}

export interface Session {
  token: string;
  expiresAt: string;
}

export interface PlayerAvatar {
  small: string;
  large: string;
}

export interface Account {
  id: string;
  username: string;
  email: string | null;
  emailConfirmed: boolean;
  hasPassword: boolean;
  discordConnected: boolean;
  githubConnected: boolean;
  canCollectAchievements: boolean;
  isAlphaTester: boolean;
  locale: Locale;
  createdAt: string;
  lastActivityAt: string;
  role: UserRole;
  isMuted: boolean;
  mutedUntil: string | null;
  avatar: PlayerAvatar | null;
  // Develops at least one game, so the header menu offers the developer portal.
  isDeveloper: boolean;
  wallCommentEmails: boolean;
  // Whether the profile and the home page show what the player is playing.
  showPresence: boolean;
}

// What anyone can see about a player. lastActiveOn is a date (YYYY-MM-DD) with no time.
// The roles shown publicly; players have none, so their role is never revealed.
export type StaffRole = "moderator" | "admin";

// badges and photoBadges are the ones the profile features, out of badgeCount held.
export interface PublicPlayer {
  username: string;
  createdAt: string;
  lastActiveOn: string;
  avatar: PlayerAvatar | null;
  role: StaffRole | null;
  badgeCount: number;
  badges: Badge[];
  photoBadges: Badge[];
  // What the player is playing right now; null when not playing or hidden.
  presence: PlayerPresence | null;
}

// The signed-in player's badges (rarest first) and the keys featured on the card and the photo, in order.
export interface MyBadges {
  held: Badge[];
  banner: string[];
  photo: string[];
}

// A medal the signed-in player holds, with its game.
export interface HeldMedal {
  tier: MedalTier;
  game: ProgressGame;
  upgradedAt: string;
}

// The signed-in player's medals (best and newest first) and the game slugs each card features by their choice, in order.
export interface MyMedals {
  held: HeldMedal[];
  platinum: string[];
  gold: string[];
  silver: string[];
}

export interface OAuthStart {
  authorizeUrl: string;
  state: string;
  codeVerifier: string;
}

export type OAuthSignIn =
  | { status: "signed-in"; session: Session }
  | { status: "pending"; pendingToken: string; email: string | null; suggestedUsername: string };

type Accepted = { status: string };

const base = "/api/v1/auth";

export const register = (input: { email: string; password: string; username: string; locale: Locale }, visitor: VisitorContext) =>
  apiSend<Accepted>("POST", `${base}/register`, input, visitor);

export const confirmEmail = (token: string, visitor: VisitorContext) =>
  apiSend<Accepted>("POST", `${base}/confirm-email`, { token }, visitor);

export const resendConfirmation = (email: string, locale: Locale, visitor: VisitorContext) =>
  apiSend<Accepted>("POST", `${base}/resend-confirmation`, { email, locale }, visitor);

export const signIn = (email: string, password: string, visitor: VisitorContext) =>
  apiSend<Session>("POST", `${base}/sign-in`, { email, password }, visitor);

export const signOut = (visitor: VisitorContext) => apiSend<void>("POST", `${base}/sign-out`, undefined, visitor);

export const getMe = (visitor: VisitorContext): Promise<ApiResult<Account>> => apiSend<Account>("GET", `${base}/me`, undefined, visitor);

// Also starts the first-password flow for accounts created through Discord or GitHub.
export const forgotPassword = (email: string, locale: Locale, visitor: VisitorContext) =>
  apiSend<Accepted>("POST", `${base}/forgot-password`, { email, locale }, visitor);

export const resetPassword = (token: string, password: string, visitor: VisitorContext) =>
  apiSend<Accepted>("POST", `${base}/reset-password`, { token, password }, visitor);

export const isUsernameAvailable = (username: string, visitor: VisitorContext) =>
  apiSend<{ available: boolean; reserved: boolean }>("GET", `${base}/usernames/available?username=${encodeURIComponent(username)}`, undefined, visitor);

export const addEmail = (email: string, locale: Locale, visitor: VisitorContext) =>
  apiSend<Accepted>("POST", `${base}/email/add`, { email, locale }, visitor);

export const uploadPhoto = (content: ArrayBuffer, visitor: VisitorContext) =>
  apiUpload<PlayerAvatar>(`${base}/photo?rightsConfirmed=true`, content, visitor);

export const deletePhoto = (visitor: VisitorContext) => apiSend<void>("DELETE", `${base}/photo`, undefined, visitor);

// A player's public information, with badge text in the page's language; a 404 means no such active player.
export async function getPublicPlayer(username: string, locale: Locale, visitor: VisitorContext): Promise<ApiResult<PublicPlayer>> {
  const result = await apiSend<PublicPlayer>("GET", `/api/v1/users/${encodeURIComponent(username)}?lang=${locale}`, undefined, visitor);
  if (!result.ok) {
    const mock = result.status === 404 ? await devMockPlayer(username, locale) : null;
    return mock ? { ok: true, status: 200, data: mock } : result;
  }
  const presence = await devPlayerPresence(locale, result.data.username);
  return presence === undefined ? result : { ...result, data: { ...result.data, presence } };
}

export const getMyBadges = (locale: Locale, visitor: VisitorContext) => apiSend<MyBadges>("GET", `${base}/badges?lang=${locale}`, undefined, visitor);

export const setFeaturedBadges = (banner: string[], photo: string[], visitor: VisitorContext) =>
  apiSend<void>("PUT", `${base}/badges/featured`, { banner, photo }, visitor);

export const getMyMedals = (visitor: VisitorContext) => apiSend<MyMedals>("GET", `${base}/medals`, undefined, visitor);

export const setFeaturedMedals = (featured: Record<MedalTier, string[]>, visitor: VisitorContext) =>
  apiSend<void>("PUT", `${base}/medals/featured`, featured, visitor);

// The platforms offered for sign-in (those configured on the API); the same for every visitor.
export async function getPlatforms(): Promise<Platform[]> {
  "use cache";
  cacheLife("hours");

  const result = await apiGet<{ providers: string[] }>(`${base}/providers`);
  if (!result.ok) throw new Error(`Loading sign-in platforms failed with status ${result.status}.`);
  return result.data.providers.filter(isPlatform);
}

export const startOAuth = (platform: Platform, visitor: VisitorContext) =>
  apiSend<OAuthStart>("POST", `${base}/oauth/${platform}/start`, {}, visitor);

export const completeOAuth = (platform: Platform, code: string, codeVerifier: string, visitor: VisitorContext) =>
  apiSend<OAuthSignIn>("POST", `${base}/oauth/${platform}/complete`, { code, codeVerifier }, visitor);

export const completeSignup = (pendingToken: string, username: string, locale: Locale, visitor: VisitorContext) =>
  apiSend<Session>("POST", `${base}/oauth/complete-signup`, { pendingToken, username, locale }, visitor);

export const connectPlatform = (platform: Platform, code: string, codeVerifier: string, visitor: VisitorContext) =>
  apiSend<{ provider: Platform; emailOffer: string | null }>("POST", `${base}/oauth/${platform}/connect`, { code, codeVerifier }, visitor);

export const disconnectPlatform = (platform: Platform, visitor: VisitorContext) =>
  apiSend<void>("DELETE", `${base}/connections/${platform}`, undefined, visitor);

export const setEmailPreferences = (wallComments: boolean, visitor: VisitorContext) =>
  apiSend<void>("PUT", `${base}/email-preferences`, { wallComments }, visitor);

export const setPresenceVisibility = (show: boolean, visitor: VisitorContext) =>
  apiSend<void>("PUT", `${base}/presence-visibility`, { show }, visitor);
