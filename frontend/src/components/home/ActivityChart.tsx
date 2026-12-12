import { Card } from "@/components/ui/Card";
import type { Locale } from "@/i18n/config";
import { formatNumber, interpolate, plural, type PluralForms } from "@/i18n/format";
import type { PresenceSlot } from "@/lib/api/presence";
import { cx } from "@/lib/cx";
import { ActivityBarsTooltip } from "./ActivityBarsTooltip";

export interface ActivityChartLabels {
  heading: string;
  ago: string;
  now: string;
  metrics: Record<"now" | "peak" | "average" | "low", string>;
  summary: string;
  bar: PluralForms;
}

const barWidth = 8;
const barGap = 2;
const chartHeight = 96;
const metricOrder = ["peak", "average", "low"] as const;
const targetSteps = 4;

/** The y-axis top and step: a round step (1, 2, or 5 × 10ⁿ, never below one player) that splits
 *  the peak into about four parts, and the first multiple of it at or above the peak.
**/
function axisScale(peak: number): { top: number; step: number } {
  const raw = Math.max(peak, 1) / targetSteps;
  const magnitude = 10 ** Math.floor(Math.log10(raw));
  const fraction = raw / magnitude;
  const step = Math.max(1, (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10) * magnitude);
  return { top: Math.max(step, Math.ceil(peak / step) * step), step };
}

/** Players online in each half-hour of the last 24 hours, as plain SVG bars (no chart library).
 *  The last bar is the current half-hour, in green. Times are relative ("24 h ago" to "Now"), so the
 *  server-rendered chart needs no time zone. The y-axis adjusts its round steps to the peak; its
 *  labels are HTML beside the SVG, so they never stretch with the bars. Hovering or tapping a bar shows its count (`ActivityBarsTooltip`). On desktop the bars take two thirds of the card's
 *  height and the metrics (playing now, large, then peak, average, and low) the rest, so the bars don't look stretched.
**/
export function ActivityChart({
  history,
  playingNow,
  locale,
  labels,
  className,
}: {
  history: PresenceSlot[];
  // Every player in a game right now; the chart's headline number.
  playingNow: number;
  locale: Locale;
  labels: ActivityChartLabels;
  className?: string;
}) {
  const counts = history.map((slot) => slot.players);
  const peak = Math.max(0, ...counts);
  const average = counts.length > 0 ? Math.round(counts.reduce((sum, count) => sum + count, 0) / counts.length) : 0;
  const low = counts.length > 0 ? Math.min(...counts) : 0;
  const metrics = { peak, average, low };
  const { top, step } = axisScale(peak);
  const ticks = Array.from({ length: Math.round(top / step) + 1 }, (_, index) => index * step);
  const width = history.length * (barWidth + barGap) - barGap;
  const format = (count: number) => formatNumber(locale, count);
  const barHeight = (players: number) => (players === 0 ? 2 : Math.max(4, (players / top) * chartHeight));

  return (
    <Card className={cx("flex flex-col gap-3 p-4", className)}>
      <h3 className="font-display text-lg font-semibold">{labels.heading}</h3>
      <div className="grid h-40 grid-cols-[auto_minmax(0,1fr)] grid-rows-[minmax(0,1fr)_auto] gap-x-2 gap-y-2 lg:h-auto lg:min-h-0 lg:flex-2">
        <div aria-hidden="true" className="relative font-mono text-[0.625rem] leading-none text-subtle">
          {/** Invisible copy of the widest label, so the column is exactly as wide as it needs. **/}
          <span className="invisible">{format(top)}</span>
          {ticks.map((tick) => (
            <span key={tick} className="absolute right-0 -translate-y-1/2" style={{ top: `${(1 - tick / top) * 100}%` }}>
              {format(tick)}
            </span>
          ))}
        </div>
        <div className="relative">
          <svg
            role="img"
            aria-label={interpolate(labels.summary, { now: format(playingNow), peak: format(peak), average: format(average), low: format(low) })}
            viewBox={`0 0 ${width} ${chartHeight}`}
            preserveAspectRatio="none"
            className="size-full"
          >
            {ticks.map((tick) => {
              const y = chartHeight - (tick / top) * chartHeight;
              return (
                <line
                  key={tick}
                  x1={0}
                  x2={width}
                  y1={y}
                  y2={y}
                  vectorEffect="non-scaling-stroke"
                  strokeDasharray={tick === 0 ? undefined : "3 3"}
                  className="stroke-border"
                />
              );
            })}
            {history.map((slot, index) => {
              const height = barHeight(slot.players);
              const last = index === history.length - 1;
              return (
                <rect
                  key={slot.start}
                  x={index * (barWidth + barGap)}
                  y={chartHeight - height}
                  width={barWidth}
                  height={height}
                  rx={2}
                  className={last ? "fill-success" : slot.players === 0 ? "fill-border" : "fill-accent"}
                />
              );
            })}
          </svg>
          <ActivityBarsTooltip
            bars={history.map((slot) => ({
              label: plural(locale, slot.players, labels.bar),
              heightPercent: (barHeight(slot.players) / chartHeight) * 100,
            }))}
          />
        </div>
        <div aria-hidden="true" className="col-start-2 flex justify-between text-xs text-subtle">
          <span>{labels.ago}</span>
          <span>{labels.now}</span>
        </div>
      </div>
      {/** Playing now stands out on the left; peak, average, and low are a small aligned list beside it. **/}
      <dl className="flex items-center gap-3 border-t border-border pt-3 lg:flex-1">
        <div className="flex shrink-0 flex-col-reverse gap-0.5">
          <dt className="text-xs text-muted">{labels.metrics.now}</dt>
          <dd className="font-mono text-4xl leading-none font-semibold text-success">{format(playingNow)}</dd>
        </div>
        <div className="flex min-w-0 flex-1 flex-col gap-1.5 border-l border-border pl-3">
          {metricOrder.map((key) => (
            <div key={key} className="flex items-baseline justify-between gap-3">
              <dt className="truncate text-xs text-muted">{labels.metrics[key]}</dt>
              <dd className="font-mono text-sm font-semibold">{format(metrics[key])}</dd>
            </div>
          ))}
        </div>
      </dl>
    </Card>
  );
}
