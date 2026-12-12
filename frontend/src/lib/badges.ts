import type { RarityTier } from "@/lib/api/games";

// Badge vocabulary shared by server and client components (lib/api/ is server-only).
export type BadgeKind = "award" | "recognition" | "role" | "event" | "contribution";

// How many badges a profile features: on the profile card and on the photo's bottom edge.
export const bannerBadgeLimit = 6;
export const photoBadgeLimit = 3;

// A badge as the API returns it, with its name and description already in the page's language.
export interface Badge {
  key: string;
  kind: BadgeKind;
  rarity: RarityTier;
  name: string;
  description: string;
  grantedAt: string;
}

const badgeKeyPattern = /^[a-z]+(_[a-z]+)*$/;

// A well-formed badge key (the API checks that it exists).
export const isBadgeKey = (key: string) => key.length <= 48 && badgeKeyPattern.test(key);
