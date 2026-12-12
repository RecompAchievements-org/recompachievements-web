import { Badge } from "@/components/ui/Badge";
import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { plural } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import type { PublicPlayer } from "@/lib/api/accounts";
import { bannerBadgeLimit } from "@/lib/badges";
import { BadgeDetails } from "./BadgeDetails";
import { badgeDetailsData } from "./badgeDetailsData";
import { BadgeIcon } from "./BadgeIcon";

// Up to six badges: two rows of three on phones, one row of six from tablets up.
const gridClasses = "grid grid-cols-3 gap-3 sm:grid-cols-6";

/** A compact card with the badges the player features (one to six, chosen in Settings or the rarest
 *  by default) and the total they've earned.
**/
export async function ProfileBadges({ player }: { player: PublicPlayer }) {
  const locale = await getLocale();
  const messages = await getMessages();
  const { profile } = messages;
  const copy = profile.badges;

  return (
    <Card className="flex flex-col gap-3 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="font-display text-lg font-semibold">{copy.heading}</h2>
        <Badge tone="gold">{plural(locale, player.badgeCount, copy.count)}</Badge>
      </div>
      {player.badges.length === 0 ? (
        <p className="py-2 text-center text-sm text-subtle">{copy.none}</p>
      ) : (
        <ul className={gridClasses}>
          {player.badges.map((badge) => (
            <li key={badge.key} className="min-w-0">
              <BadgeDetails
                details={badgeDetailsData(badge, locale, messages)}
                className="flex w-full flex-col items-center gap-1.5 rounded-md p-0.5 text-center transition-colors hover:bg-surface-raised"
              >
                <BadgeIcon badgeKey={badge.key} kind={badge.kind} rarity={badge.rarity} className="h-auto w-9" />
                <span className="line-clamp-3 text-xs leading-tight font-medium text-muted">{badge.name}</span>
              </BadgeDetails>
            </li>
          ))}
        </ul>
      )}
    </Card>
  );
}

// Same layout as ProfileBadges, so nothing shifts when it arrives.
export function ProfileBadgesSkeleton() {
  return (
    <Card className="flex flex-col gap-3 p-4">
      <SkeletonText widths={["w-24"]} className="font-display text-lg" />
      <div className={gridClasses}>
        {Array.from({ length: bannerBadgeLimit }, (_, index) => (
          <div key={index} className="flex flex-col items-center gap-1.5">
            <Skeleton className="h-11 w-9" />
            <SkeletonText widths={["w-4/5", "w-1/2"]} className="w-full text-center text-xs leading-tight" />
          </div>
        ))}
      </div>
    </Card>
  );
}
