import type { Locale } from "@/i18n/config";
import { formatDate, interpolate } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import type { RarityTier } from "@/lib/api/games";
import type { Badge, BadgeKind } from "@/lib/badges";

export interface BadgeDetailsData {
  key: string;
  kind: BadgeKind;
  rarity: RarityTier;
  name: string;
  kindLabel: string;
  rarityLabel: string;
  description: string;
  unlockedLabel: string;
}

// Ready-to-show details of one badge for the BadgeDetails popover; the API already translated its name and description.
export function badgeDetailsData(badge: Badge, locale: Locale, messages: Messages): BadgeDetailsData {
  const copy = messages.profile.badges;
  const date = formatDate(locale, new Date(badge.grantedAt), { dateStyle: "medium", timeZone: "UTC" });
  return {
    key: badge.key,
    kind: badge.kind,
    rarity: badge.rarity,
    name: badge.name,
    kindLabel: copy.kinds[badge.kind],
    rarityLabel: messages.rarity[badge.rarity],
    description: badge.description,
    unlockedLabel: interpolate(copy.unlocked, { date }),
  };
}
