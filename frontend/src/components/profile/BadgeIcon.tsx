import type { ReactNode } from "react";
import type { RarityTier } from "@/lib/api/games";
import type { BadgeKind } from "@/lib/badges";
import { cx } from "@/lib/cx";

const rarityClasses: Record<RarityTier, string> = {
  common: "text-rarity-common",
  uncommon: "text-rarity-uncommon",
  rare: "text-rarity-rare",
  epic: "text-rarity-epic",
  legendary: "text-rarity-legendary",
};

const stroke = { fill: "none", stroke: "currentColor", strokeWidth: 3, strokeLinecap: "round", strokeLinejoin: "round" } as const;

// The fallback for a badge without its own glyph yet: one per kind.
const kindGlyphs: Record<BadgeKind, ReactNode> = {
  award: <path d="m24 14 3.3 7.2 7.7.8-5.8 5.2 1.7 7.8-6.9-4-6.9 4 1.7-7.8L13 22l7.7-.8z" fill="currentColor" />,
  recognition: <path d="m15.5 25.5 6 6 11-12.5" {...stroke} />,
  role: <path d="m24 14 9 3v8c0 6-4 9.5-9 11-5-1.5-9-5-9-11v-8z" fill="currentColor" />,
  event: <path d="M17 35V15m0 1h14l-3.5 5 3.5 5H17" {...stroke} />,
  contribution: <path d="m19 18-7 7 7 7m10-14 7 7-7 7" {...stroke} />,
};

// Each badge's own glyph, by its catalog key.
const badgeGlyphs: Record<string, ReactNode> = {
  // A group: one person in front, two behind at the sides.
  community_member: (
    <g {...stroke}>
      <circle cx="24" cy="18" r="3.5" />
      <path d="M18 33.5c0-4.2 2.6-7 6-7s6 2.8 6 7" />
      <path d="M17 21a2.5 2.5 0 1 1-5 0 2.5 2.5 0 0 1 5 0zm19 0a2.5 2.5 0 1 1-5 0 2.5 2.5 0 0 1 5 0zM10 33c0-3.2 1.8-5.3 4.5-5.3M38 33c0-3.2-1.8-5.3-4.5-5.3" strokeWidth="2.5" />
    </g>
  ),
  first_comment: <path d="M15 16h18a1 1 0 0 1 1 1v11a1 1 0 0 1-1 1H23l-6 5v-5h-2a1 1 0 0 1-1-1V17a1 1 0 0 1 1-1z" {...stroke} />,
  alpha_tester: <path d="M21 14v8.5l-6.4 10.8c-.8 1.3.2 2.7 1.7 2.7h15.4c1.5 0 2.5-1.4 1.7-2.7L27 22.5V14m-8 0h10M17.5 29h13" {...stroke} />,
  developer: <path d="m15 19 6 5.5-6 5.5m10 2h9" {...stroke} />,
  moderator: <path d="m24 14 9 3v8c0 6-4 9.5-9 11-5-1.5-9-5-9-11v-8zm-4 11 3 3 5-6" {...stroke} />,
  admin: (
    <>
      <path d="M15 31.5 13.5 18l6.5 5.5 4-8.5 4 8.5 6.5-5.5L33 31.5z" fill="currentColor" />
      <path d="M15 35h18" {...stroke} />
    </>
  ),
  bug_hunter: (
    <path
      d="M24 19.5c3.6 0 5.5 3.2 5.5 7.5S27.6 35 24 35s-5.5-3.7-5.5-8 1.9-7.5 5.5-7.5zM24 21v14M21 16l1.5 3.5M27 16l-1.5 3.5M18.5 25H14m15.5 0H34m-15.2 5.5L15 33m14.2-2.5L33 33"
      {...stroke}
    />
  ),
  community_translator: (
    <g {...stroke}>
      <circle cx="24" cy="25" r="10" />
      <path d="M14 25h20M24 15c-3 3-4.5 6.5-4.5 10s1.5 7 4.5 10c3-3 4.5-6.5 4.5-10s-1.5-7-4.5-10z" />
    </g>
  ),
  sdk_contributor: <path d="m24 14 9.5 5.2v10.6L24 35l-9.5-5.2V19.2zm-9.5 5.2 9.5 5.2 9.5-5.2M24 24.4V35" {...stroke} />,
  recomp_pioneer: (
    <g {...stroke}>
      <path d="M24 13c4 3 5.5 7.5 5 13l-1.5 4h-7L19 26c-.5-5.5 1-10 5-13zm-4.8 12.5L15.5 29v4.5l4.5-2.5m8.8-5.5 3.7 3.5v4.5L28 31m-6 3 2 2.5 2-2.5" />
      <circle cx="24" cy="21.5" r="2" strokeWidth="2" />
    </g>
  ),
};

/** The site's original badge: a tall hexagon with two ribbon tails, colored by rarity, with the
 *  badge's own glyph (or its kind's, for a badge that has none yet). The base is opaque so it stays readable over a profile photo. Decorative: its
 *  name and details come from the BadgeDetails button around it.
**/
export function BadgeIcon({ badgeKey, kind, rarity, className }: { badgeKey: string; kind: BadgeKind; rarity: RarityTier; className?: string }) {
  return (
    <svg viewBox="0 0 48 58" aria-hidden="true" className={cx("shrink-0", rarityClasses[rarity], className)}>
      <path d="M11 38.5 19.5 43.5 15.5 56.5 12 50.5 4.5 52zM37 38.5 28.5 43.5 32.5 56.5 36 50.5 43.5 52z" fill="currentColor" fillOpacity="0.6" />
      <path d="M24 2 43 13v24L24 48 5 37V13z" className="fill-surface" />
      <path d="M24 2 43 13v24L24 48 5 37V13z" fill="currentColor" fillOpacity="0.16" stroke="currentColor" strokeWidth="2.5" strokeLinejoin="round" />
      {badgeGlyphs[badgeKey] ?? kindGlyphs[kind]}
    </svg>
  );
}
