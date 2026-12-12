import { connection } from "next/server";
import { SkeletonText } from "@/components/ui/Skeleton";
import { formatNumber } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getPlatformStats, type PlatformStats } from "@/lib/api/presence";

const gridClasses = "grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-6";
// The number shows above its label; the label stays first in the markup, as a <dl> needs.
const tileClasses = "flex flex-col-reverse justify-end gap-1 rounded-xl border bg-surface bg-linear-to-br to-transparent px-4 py-3";
const valueClasses = "font-mono text-xl font-semibold";
const labelClasses = "flex min-w-0 items-start gap-1.5 text-sm text-muted";
const order: (keyof PlatformStats)[] = ["games", "achievements", "players", "hardcoreUnlocks", "softcoreUnlocks", "hoursPlayed"];

/** Each stat has its own color, a faint tint on its tile and its icon beside the label, and a small
 *  line icon in the site's 24-unit stroke style.
**/
const statStyles: Record<keyof PlatformStats, { tile: string; icon: string; path: string }> = {
  games: {
    tile: "border-accent/25 from-accent/10",
    icon: "text-accent",
    path: "M6 9h12a4 4 0 0 1 4 4v1a3 3 0 0 1-5.4 1.8L15 14H9l-1.6 1.8A3 3 0 0 1 2 14v-1a4 4 0 0 1 4-4zM8 11v3M6.5 12.5h3M15.5 12h.01M17.5 13.5h.01",
  },
  achievements: {
    tile: "border-rarity-epic/25 from-rarity-epic/10",
    icon: "text-rarity-epic",
    path: "M8 4h8v5a4 4 0 0 1-8 0zM8 6H5a3 3 0 0 0 3 4M16 6h3a3 3 0 0 1-3 4M12 13v4M9 20h6M10 17h4",
  },
  players: {
    tile: "border-info/25 from-info/10",
    icon: "text-info",
    path: "M9 11a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM3 20a6 6 0 0 1 12 0M16 11a2.5 2.5 0 1 0 0-5M18 20a5 5 0 0 0-2.5-4.3",
  },
  hardcoreUnlocks: {
    tile: "border-gold/25 from-gold/10",
    icon: "text-gold",
    path: "M12 3c1 3 5 5 5 10a5 5 0 0 1-10 0c0-2.5 1.5-4 2.5-5 .5 2 1.5 3 2.5 3 0-3-1-5 0-8z",
  },
  softcoreUnlocks: {
    tile: "border-medal-silver/25 from-medal-silver/10",
    icon: "text-medal-silver",
    path: "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM8.5 12l2.5 2.5 4.5-5",
  },
  hoursPlayed: {
    tile: "border-success/25 from-success/10",
    icon: "text-success",
    path: "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 7v5l3 2",
  },
};

function StatIcon({ stat }: { stat: keyof PlatformStats }) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" className={`mt-0.5 size-4 shrink-0 ${statStyles[stat].icon}`}>
      <path d={statStyles[stat].path} />
    </svg>
  );
}

// The platform's totals, refreshed every hour.
export async function CommunityStats() {
  await connection();
  const locale = await getLocale();
  const { home } = await getMessages();

  let stats: PlatformStats;
  try {
    stats = await getPlatformStats();
  } catch (error) {
    console.error("Platform stats unavailable", error);
    return <p className="text-sm text-muted">{home.stats.unavailable}</p>;
  }

  return (
    <dl className={gridClasses}>
      {order.map((key) => (
        <div key={key} className={`${tileClasses} ${statStyles[key].tile}`}>
          <dt className={labelClasses}>
            <StatIcon stat={key} />
            <span className="min-w-0">{home.stats.labels[key]}</span>
          </dt>
          <dd className={`${valueClasses} ${key === "hardcoreUnlocks" ? "text-gold" : ""}`}>{formatNumber(locale, stats[key])}</dd>
        </div>
      ))}
    </dl>
  );
}

// Same tiles as the loaded stats, so nothing shifts when they arrive.
export function CommunityStatsSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className={gridClasses}>
      {order.map((key) => (
        <div key={key} className={`${tileClasses} ${statStyles[key].tile}`}>
          <SkeletonText widths={["w-24"]} className="text-sm" />
          <SkeletonText widths={["w-16"]} className={valueClasses} />
        </div>
      ))}
    </div>
  );
}
