import { interpolate } from "@/i18n/format";
import type { PlayerPresence } from "@/lib/api/presence";
import { cx } from "@/lib/cx";

export interface PresenceLabels {
  // "Playing {game}", when the game sends no presence text.
  playing: string;
  // "{game}: {text}", the game and its presence text.
  withText: string;
}

// The line that says what a player is doing, with the game's name.
export function presenceLabel(presence: PlayerPresence, labels: PresenceLabels): string {
  const game = presence.game.title;
  return presence.text ? interpolate(labels.withText, { game, text: presence.text }) : interpolate(labels.playing, { game });
}

/** What a player is playing right now, in green with a live dot. The text comes from the game (its
 *  presence template filled in by the API) and is always rendered as plain text. With singleLine,
 *  long text ends in "…" and the full line shows on hover.
**/
export function PresenceLine({ label, singleLine = false, className }: { label: string; singleLine?: boolean; className?: string }) {
  return (
    <p className={cx("flex gap-2 text-sm font-medium text-success", singleLine ? "items-center" : "items-start", className)}>
      <span aria-hidden="true" className={cx("relative flex size-2 shrink-0", !singleLine && "mt-1.5")}>
        <span className="absolute inset-0 rounded-full bg-success opacity-60 motion-safe:animate-ping" />
        <span className="relative size-2 rounded-full bg-success" />
      </span>
      <span className={cx("min-w-0", singleLine ? "truncate" : "wrap-anywhere")} title={singleLine ? label : undefined}>
        {label}
      </span>
    </p>
  );
}
