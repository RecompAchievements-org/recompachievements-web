import Image from "next/image";
import type { AchievementIconUrls, RarityTier } from "@/lib/api/games";
import { cx } from "@/lib/cx";

// Frame and text colors per rarity tier, around an achievement's icon or its placeholder star.
export const achievementIconClasses = {
  common: "border-rarity-common/40 text-rarity-common",
  uncommon: "border-rarity-uncommon/40 text-rarity-uncommon",
  rare: "border-rarity-rare/40 text-rarity-rare",
  epic: "border-rarity-epic/40 text-rarity-epic",
  legendary: "border-rarity-legendary/40 text-rarity-legendary",
} as const;

/** An achievement's square icon in its rarity frame, or the original ★ placeholder when its
 *  developers haven't uploaded one. A locked achievement keeps its icon in view but steps back:
 *  grayscale and faded, with a small lock on the corner (a placeholder becomes the lock itself).
 *  Icons skip the image optimizer, so a staff takedown leaves no copy behind. Decorative: the
 *  achievement's title always sits beside it. The size comes from className (size-12 by default).
**/
export function AchievementIcon({
  icon,
  rarityTier,
  locked = false,
  className = "size-12 text-xl",
}: {
  icon: AchievementIconUrls | null | undefined;
  rarityTier: RarityTier;
  locked?: boolean;
  className?: string;
}) {
  const frame = cx(
    "relative grid shrink-0 place-items-center rounded-lg border bg-surface-raised font-display",
    locked ? "border-border text-subtle" : achievementIconClasses[rarityTier],
    className,
  );

  if (!icon) {
    return (
      <span aria-hidden="true" className={frame}>
        {locked ? <LockIcon /> : "★"}
      </span>
    );
  }

  return (
    <span aria-hidden="true" className={frame}>
      <Image
        src={icon.small}
        alt=""
        width={96}
        height={96}
        unoptimized
        className={cx("size-full rounded-[inherit] object-cover", locked && "opacity-45 grayscale")}
      />
      {locked && (
        <span className="absolute -right-1.5 -bottom-1.5 grid size-5 place-items-center rounded-full border border-border bg-surface text-muted">
          <LockIcon className="size-3" />
        </span>
      )}
    </span>
  );
}

// The lock on locked achievements and their dropdown; size-5 unless a className sets another size.
export function LockIcon({ className = "size-5" }: { className?: string }) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" className={className} fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round">
      <rect x="5" y="11" width="14" height="9" rx="2" />
      <path d="M8 11V8a4 4 0 0 1 8 0v3" />
    </svg>
  );
}
