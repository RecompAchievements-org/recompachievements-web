import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { formatNumber, pluralForm } from "@/i18n/format";
import { rich } from "@/i18n/rich";
import { getLocale, getMessages } from "@/i18n/server";
import type { PublicPlayer } from "@/lib/api/accounts";
import type { RarityTier } from "@/lib/api/games";
import { bannerBadgeLimit } from "@/lib/badges";
import { BadgeDetails } from "./BadgeDetails";
import { badgeDetailsData } from "./badgeDetailsData";
import { BadgeIcon } from "./BadgeIcon";

/** Compact: the heading and count share a row above the badges, so the tiles get the card's full
 *  width, and each badge is a small tile tinted by its rarity. Up to six: two rows of three on
 *  phones, one row of six from tablets up.
**/
const cardClasses = "flex flex-col gap-2.5 p-3 sm:p-3.5";
const headerClasses = "flex items-baseline justify-between gap-3";
const gridClasses = "grid min-w-0 grid-cols-3 gap-2 sm:grid-cols-6";
const tileClasses =
  "flex h-[4.75rem] w-full flex-col items-center justify-center gap-1 rounded-lg border bg-linear-to-b to-transparent px-2 py-1.5 text-center transition-colors";
const rarityTileClasses: Record<RarityTier, string> = {
  common: "border-rarity-common/20 from-rarity-common/10 hover:border-rarity-common/60",
  uncommon: "border-rarity-uncommon/20 from-rarity-uncommon/10 hover:border-rarity-uncommon/60",
  rare: "border-rarity-rare/20 from-rarity-rare/10 hover:border-rarity-rare/60",
  epic: "border-rarity-epic/20 from-rarity-epic/10 hover:border-rarity-epic/60",
  legendary: "border-rarity-legendary/20 from-rarity-legendary/10 hover:border-rarity-legendary/60",
};

/** A compact card with the badges the player features (one to six, chosen in Settings or the rarest
 *  by default) and the total they've earned.
**/
export async function ProfileBadges({ player }: { player: PublicPlayer }) {
  const locale = await getLocale();
  const messages = await getMessages();
  const { profile } = messages;
  const copy = profile.badges;

  return (
    <Card className={cardClasses}>
      <div className={headerClasses}>
        <h2 className="font-display text-lg leading-tight font-semibold">{copy.heading}</h2>
        {/** "4 earned": the number large in gold, the word small beside it. **/}
        <p className="flex items-baseline gap-1.5 text-xs font-semibold tracking-wide text-subtle uppercase">
          {rich(pluralForm(locale, player.badgeCount, copy.count), {
            count: <span className="font-mono text-xl leading-none text-gold">{formatNumber(locale, player.badgeCount)}</span>,
          })}
        </p>
      </div>
      {player.badges.length === 0 ? (
        <p className="py-2 text-center text-sm text-subtle">{copy.none}</p>
      ) : (
        <ul className={gridClasses}>
          {player.badges.map((badge) => (
            <li key={badge.key} className="min-w-0">
              <BadgeDetails details={badgeDetailsData(badge, locale, messages)} className={`${tileClasses} ${rarityTileClasses[badge.rarity]}`}>
                <BadgeIcon badgeKey={badge.key} kind={badge.kind} rarity={badge.rarity} className="h-auto w-6" />
                <span className="line-clamp-2 text-[0.6875rem] leading-tight font-medium text-muted hyphens-auto wrap-break-word">{badge.name}</span>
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
    <Card className={cardClasses}>
      <div className={headerClasses}>
        <SkeletonText widths={["w-16"]} className="font-display text-lg leading-tight" />
        <SkeletonText widths={["w-20"]} className="font-mono text-xl leading-none" />
      </div>
      <div className={gridClasses}>
        {Array.from({ length: bannerBadgeLimit }, (_, index) => (
          <Skeleton key={index} className="h-[4.75rem] w-full rounded-lg" />
        ))}
      </div>
    </Card>
  );
}
