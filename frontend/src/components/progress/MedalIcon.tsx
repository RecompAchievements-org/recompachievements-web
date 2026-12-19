import type { MedalTier } from "@/lib/medals";

export const medalClasses: Record<MedalTier, string> = {
  platinum: "text-medal-platinum",
  gold: "text-medal-gold",
  silver: "text-medal-silver",
};

// A starburst edge for Platinum: 16 points alternating between the outer and inner radius around the disc.
const rosette = `M${Array.from({ length: 32 }, (_, index) => {
  const radius = index % 2 === 0 ? 15.5 : 13;
  const angle = (index * Math.PI) / 16 - Math.PI / 2;
  return `${(24 + radius * Math.cos(angle)).toFixed(2)} ${(31 + radius * Math.sin(angle)).toFixed(2)}`;
}).join("L")}z`;

/** The site's own completion medal: a round medal on a ribbon, so it never looks like a hexagon
 *  badge or a platform's official trophy. Each tier has its own shape, not only its color: Silver
 *  is a plain disc, Gold adds an inner ring, and Platinum a starburst edge with the ring and the
 *  site's purple star. Decoration only: the text or tooltip beside it names the medal.
**/
export function MedalIcon({ tier, className }: { tier: MedalTier; className: string }) {
  return (
    <svg viewBox="0 0 48 48" aria-hidden="true" className={className}>
      <path d="M12 2h8l7 15h-8zM28 2h8l-7 15h-8z" fill="currentColor" fillOpacity="0.4" />
      {tier === "platinum" ? (
        <path d={rosette} fill="currentColor" fillOpacity="0.18" stroke="currentColor" strokeWidth="1.75" strokeLinejoin="round" />
      ) : (
        <circle cx="24" cy="31" r="14" fill="currentColor" fillOpacity="0.18" stroke="currentColor" strokeWidth="2" />
      )}
      {tier !== "silver" && <circle cx="24" cy="31" r="10" fill="none" stroke="currentColor" strokeWidth="1.25" />}
      <path d="m24 24.4 1.9 4.3 4.7.5-3.5 3.1 1 4.6-4.1-2.4-4.1 2.4 1-4.6-3.5-3.1 4.7-.5z" className={tier === "platinum" ? "fill-accent" : "fill-current"} />
    </svg>
  );
}
