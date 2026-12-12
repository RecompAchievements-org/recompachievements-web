import { Badge } from "@/components/ui/Badge";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { formatDate, interpolate, plural } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import type { Achievement } from "@/lib/api/games";
import { dayDate, type GameUnlock } from "@/lib/api/progress";

// Icon frame colors per rarity tier; placeholder icons until developers upload their own.
export const achievementIconClasses = {
  common: "border-rarity-common/40 text-rarity-common",
  uncommon: "border-rarity-uncommon/40 text-rarity-uncommon",
  rare: "border-rarity-rare/40 text-rarity-rare",
  epic: "border-rarity-epic/40 text-rarity-epic",
  legendary: "border-rarity-legendary/40 text-rarity-legendary",
} as const;

// unlock marks the row as earned by the signed-in player; locked dims one they haven't earned yet.
export async function AchievementRow({ achievement: item, unlock, locked = false }: { achievement: Achievement; unlock?: GameUnlock; locked?: boolean }) {
  const locale = await getLocale();
  const { achievement, rarity, game } = await getMessages();
  const day = (value: string) => formatDate(locale, dayDate(value), { dateStyle: "medium", timeZone: "UTC" });

  return (
    <li className={`flex items-start gap-4 rounded-xl border p-4 ${unlock ? "border-success/50" : "border-border"} ${locked ? "bg-surface/50" : "bg-surface"}`}>
      {/** A locked achievement keeps the theme's colors but steps back: a lock instead of the
       *  rarity star, softer text, and neutral badges.
      **/}
      <div
        aria-hidden="true"
        className={`grid size-12 shrink-0 place-items-center rounded-lg border bg-surface-raised font-display text-xl ${locked ? "border-border text-subtle" : achievementIconClasses[item.rarityTier]}`}
      >
        {locked ? <LockIcon /> : "★"}
      </div>
      <div className="flex min-w-0 flex-col gap-1">
        <h3 className={`font-semibold ${locked ? "text-muted" : ""}`}>{item.title}</h3>
        <p className={`text-sm ${locked ? "text-subtle" : "text-muted"}`}>{item.description}</p>
        <div className="mt-1 flex flex-wrap gap-2">
          <Badge tone={locked ? undefined : "gold"}>{plural(locale, item.points, achievement.points)}</Badge>
          <Badge tone={locked ? undefined : item.rarityTier}>{rarity[item.rarityTier]}</Badge>
          {item.kind !== "standard" && <Badge>{game.kind[item.kind]}</Badge>}
          {unlock && <Badge tone="success">{interpolate(game.unlockedOn, { date: day(unlock.unlockedOn) })}</Badge>}
          {unlock?.hardcoreOn && <Badge tone="accent">{game.hardcore}</Badge>}
        </div>
      </div>
    </li>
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

// Same layout and sizes as AchievementRow.
export function AchievementRowSkeleton() {
  return (
    <li className="flex items-start gap-4 rounded-xl border border-border bg-surface p-4">
      <Skeleton className="size-12 shrink-0 rounded-lg" />
      <div className="flex min-w-0 flex-1 flex-col gap-1">
        <SkeletonText widths={["w-1/3"]} className="font-semibold" />
        <SkeletonText widths={["w-full sm:w-2/3", "w-1/2 sm:hidden"]} className="text-sm" />
        <div className="mt-1 flex gap-2">
          <Skeleton className="h-[22px] w-14" />
          <Skeleton className="h-[22px] w-20" />
        </div>
      </div>
    </li>
  );
}
