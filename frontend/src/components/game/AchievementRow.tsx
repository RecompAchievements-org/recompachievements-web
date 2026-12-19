import { AchievementIcon } from "@/components/game/AchievementIcon";
import { Badge } from "@/components/ui/Badge";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { formatDate, interpolate, plural } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import type { Achievement } from "@/lib/api/games";
import { dayDate, type GameUnlock } from "@/lib/api/progress";

// unlock marks the row as earned by the signed-in player; locked dims one they haven't earned yet.
export async function AchievementRow({ achievement: item, unlock, locked = false }: { achievement: Achievement; unlock?: GameUnlock; locked?: boolean }) {
  const locale = await getLocale();
  const { achievement, rarity, game } = await getMessages();
  const day = (value: string) => formatDate(locale, dayDate(value), { dateStyle: "medium", timeZone: "UTC" });

  return (
    <li className={`flex items-start gap-4 rounded-xl border p-4 ${unlock ? "border-success/50" : "border-border"} ${locked ? "bg-surface/50" : "bg-surface"}`}>
      {/** A locked achievement keeps the theme's colors but steps back: a dimmed icon with a lock,
       *  softer text, and neutral badges.
      **/}
      <AchievementIcon icon={item.icon} rarityTier={item.rarityTier} locked={locked} />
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
