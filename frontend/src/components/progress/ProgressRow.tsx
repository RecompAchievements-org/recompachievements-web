import Link from "next/link";
import type { ReactNode } from "react";
import { GameArt } from "@/components/game/GameArt";
import { MedalIcon, medalClasses } from "@/components/progress/MedalIcon";
import { Card } from "@/components/ui/Card";
import { IconTooltip } from "@/components/ui/IconTooltip";
import { localizePath, type Locale } from "@/i18n/config";
import { formatNumber, formatPlaytime, interpolate, plural } from "@/i18n/format";
import { rich } from "@/i18n/rich";
import type { Messages } from "@/i18n/server";
import { completionPercent, type GameProgress } from "@/lib/api/progress";

export function ProgressBar({ label, percent }: { label: string; percent: number }) {
  return (
    <div
      role="progressbar"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={percent}
      className="h-2 overflow-hidden rounded-full bg-surface-raised"
    >
      <div className="h-full rounded-full bg-accent" style={{ width: `${percent}%` }} />
    </div>
  );
}

// "9 of 13 achievements · 49 pts", shared by the progress rows and the last game played.
export function progressLine({ unlocked, achievementCount, points }: GameProgress, locale: Locale, messages: Messages) {
  return interpolate(messages.progress.gameLine, {
    unlocked: formatNumber(locale, unlocked),
    total: formatNumber(locale, achievementCount),
    points: plural(locale, points, messages.achievement.points),
  });
}

// "Playtime: 12h 30m" with the time in green; nothing before any time played online was recorded.
export function PlaytimeText({ seconds, locale, messages }: { seconds: number; locale: Locale; messages: Messages }) {
  if (seconds <= 0) return null;
  return (
    <p className="text-sm text-muted">
      {rich(messages.progress.playtime, { time: <span className="font-semibold text-success">{formatPlaytime(locale, seconds)}</span> })}
    </p>
  );
}

// `action` adds a control beside the playtime, such as reporting the row.
export function ProgressRow({ row, locale, messages, action }: { row: GameProgress; locale: Locale; messages: Messages; action?: ReactNode }) {
  const { game } = row;
  const percent = completionPercent(row);
  const played = row.playedSeconds > 0;

  return (
    <li>
      <Card className="flex items-center gap-4 p-4">
        <GameArt image={game.art?.icon ?? game.art?.cover} game={game} variant="thumb" sizes="64px" className="size-14 shrink-0 sm:size-16" />
        <div className="flex min-w-0 flex-1 flex-col gap-2">
          <div className="flex items-baseline justify-between gap-3">
            <Link href={localizePath(locale, `/games/${game.slug}`)} className="min-w-0 font-semibold wrap-anywhere hover:text-accent">
              {game.title}
            </Link>
            <span className="flex shrink-0 items-center gap-2">
              {row.medal && (
                <IconTooltip label={messages.progress.medals[row.medal]} text={messages.progress.medals[row.medal]}>
                  <MedalIcon tier={row.medal} className={`size-6 ${medalClasses[row.medal]}`} />
                </IconTooltip>
              )}
              <span className="font-mono text-sm font-semibold text-gold">{`${formatNumber(locale, percent)}%`}</span>
            </span>
          </div>
          <ProgressBar label={game.title} percent={percent} />
          {/** The progress line on the left; playtime (and any action) on the right, wrapping under it on narrow screens. **/}
          <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
            <p className="text-sm text-muted">{progressLine(row, locale, messages)}</p>
            {(played || action) && (
              <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
                <PlaytimeText seconds={row.playedSeconds} locale={locale} messages={messages} />
                {action}
              </div>
            )}
          </div>
        </div>
      </Card>
    </li>
  );
}
