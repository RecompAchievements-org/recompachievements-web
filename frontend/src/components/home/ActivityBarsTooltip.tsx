"use client";

import { useEffect, useRef, useState } from "react";
import { cx } from "@/lib/cx";

export interface ActivityBarHint {
  // The bar's count as text, e.g. "3 players".
  label: string;
  // How tall the bar is, as a percentage of the chart.
  heightPercent: number;
}

/** An invisible column over each bar of the 24-hour chart that shows the bar's count in a tooltip:
 *  on hover with a mouse, and on tap on touch screens (tapping outside the chart hides it). Purely
 *  visual: the chart's own label already gives screen readers the summary.
**/
export function ActivityBarsTooltip({ bars }: { bars: ActivityBarHint[] }) {
  const [active, setActive] = useState<number | null>(null);
  const overlay = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (active === null) return;
    const hide = (event: PointerEvent) => {
      if (!overlay.current?.contains(event.target as Node)) setActive(null);
    };
    document.addEventListener("pointerdown", hide);
    return () => document.removeEventListener("pointerdown", hide);
  }, [active]);

  const bar = active === null ? null : bars[active];
  const edge = active === null ? null : active < 3 ? "start" : active > bars.length - 4 ? "end" : "center";

  return (
    <div ref={overlay} aria-hidden="true" className="absolute inset-0 flex touch-manipulation" onPointerLeave={(event) => event.pointerType === "mouse" && setActive(null)}>
      {bars.map((_, index) => (
        <div
          key={index}
          onPointerEnter={() => setActive(index)}
          onPointerDown={() => setActive(index)}
          className={cx("h-full flex-1 rounded-sm transition-colors", index === active && "bg-foreground/5")}
        />
      ))}
      {bar && active !== null && (
        <span
          className={cx(
            "pointer-events-none absolute z-10 -mt-1.5 -translate-y-full rounded-md border border-border-strong bg-surface-raised px-2 py-1 text-xs font-medium whitespace-nowrap shadow-lg",
            edge === "center" && "-translate-x-1/2",
            edge === "end" && "-translate-x-full",
          )}
          style={{
            left: `${((edge === "start" ? active : edge === "end" ? active + 1 : active + 0.5) / bars.length) * 100}%`,
            top: `${100 - bar.heightPercent}%`,
          }}
        >
          {bar.label}
        </span>
      )}
    </div>
  );
}
