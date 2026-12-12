import Link from "next/link";
import { connection } from "next/server";
import { GameArt } from "@/components/game/GameArt";
import { PresenceLine, presenceLabel } from "@/components/profile/PresenceLine";
import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { localizePath } from "@/i18n/config";
import { interpolate } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getPresence, type Presence } from "@/lib/api/presence";
import { ActivityChart } from "./ActivityChart";
import { PlayingNowPreview } from "./PlayingNowPreview";

const layoutClasses = "grid gap-6 lg:grid-cols-[minmax(0,1fr)_25rem]";
// The list and the chart share one fixed height; the list scrolls inside it.
const panelHeightClasses = "h-[26rem]";
const listPanelClasses = `${panelHeightClasses} overflow-y-auto overscroll-contain rounded-xl border border-border bg-surface p-2`;
const listClasses = "grid grid-cols-1 gap-1 md:grid-cols-2";
// Every row has the same height: one line for the username and one for the presence.
const rowClasses = "flex h-16 items-center gap-3 rounded-lg px-2 transition-colors hover:bg-surface-raised";
const photoClasses = "block size-11 shrink-0 overflow-hidden rounded-lg transition-opacity hover:opacity-80";
// On phones the chart comes before the list; on desktop it sits beside it, as tall as the list.
const chartClasses = "order-first lg:order-none lg:h-[26rem]";

/** Who is playing right now: the count of every player in a game, up to 20 of those who show it
 *  (photo, username, and what they're doing), and players online over the last 24 hours. Shared by
 *  every visitor and refreshed every minute.
**/
export async function PlayingNow() {
  await connection();
  const locale = await getLocale();
  const { home, profile, comments } = await getMessages();
  const copy = home.playing;

  let presence: Presence;
  try {
    presence = await getPresence(locale);
  } catch (error) {
    console.error("Presence unavailable", error);
    return <p className="text-sm text-muted">{copy.unavailable}</p>;
  }

  return (
    <div className="flex flex-col gap-4">
      <div className={layoutClasses}>
        {presence.players.length === 0 ? (
          <p className={`${panelHeightClasses} flex items-center justify-center rounded-xl border border-dashed border-border px-5 text-center text-sm text-subtle`}>
            {copy.empty}
          </p>
        ) : (
          <div className={listPanelClasses}>
            <ul className={listClasses}>
              {presence.players.map((player) => {
                const href = localizePath(locale, `/account/${player.username}`);
                return (
                  <li key={player.username} className={rowClasses}>
                    <PlayingNowPreview
                      username={player.username}
                      avatar={player.avatar}
                      href={href}
                      locale={locale}
                      labels={{ ...comments.author, open: interpolate(comments.author.open, { username: player.username }) }}
                      className={photoClasses}
                    />
                    <div className="flex min-w-0 flex-1 flex-col gap-0.5">
                      <Link href={href} className="truncate font-semibold hover:text-accent">
                        {player.username}
                      </Link>
                      <PresenceLine label={presenceLabel(player.presence, profile.presence)} singleLine />
                    </div>
                    <Link href={localizePath(locale, `/games/${player.presence.game.slug}`)} className="shrink-0 rounded-lg" aria-label={player.presence.game.title}>
                      <GameArt
                        image={player.presence.game.art?.icon ?? player.presence.game.art?.cover}
                        game={player.presence.game}
                        variant="thumb"
                        sizes="44px"
                        className="size-11"
                      />
                    </Link>
                  </li>
                );
              })}
            </ul>
          </div>
        )}
        <ActivityChart history={presence.history} playingNow={presence.playingCount} locale={locale} labels={copy.chart} className={chartClasses} />
      </div>
    </div>
  );
}

// Same layout as the loaded section, so nothing shifts when it arrives.
export function PlayingNowSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-4">
      <div className={layoutClasses}>
        <div className={listPanelClasses}>
          <ul className={listClasses}>
            {[0, 1, 2, 3, 4, 5].map((row) => (
              <li key={row} className={rowClasses}>
                <Skeleton className="size-11 shrink-0 rounded-lg" />
                <div className="flex min-w-0 flex-1 flex-col gap-0.5">
                  <SkeletonText widths={["w-24"]} />
                  <SkeletonText widths={["w-40"]} className="text-sm" />
                </div>
                <Skeleton className="size-11 shrink-0 rounded-lg" />
              </li>
            ))}
          </ul>
        </div>
        <Card className={`flex flex-col gap-3 p-4 ${chartClasses}`}>
          <SkeletonText widths={["w-32"]} className="font-display text-lg" />
          <div className="flex h-40 flex-col gap-2 lg:h-auto lg:min-h-0 lg:flex-2">
            <Skeleton className="min-h-0 w-full flex-1 rounded-md" />
            <SkeletonText widths={["w-full"]} className="text-xs" />
          </div>
          <div className="flex items-center gap-3 border-t border-border pt-3 lg:flex-1">
            <div className="flex shrink-0 flex-col gap-0.5">
              <Skeleton className="h-9 w-16 rounded-md" />
              <SkeletonText widths={["w-20"]} className="text-xs" />
            </div>
            <div className="flex min-w-0 flex-1 flex-col gap-1.5 border-l border-border pl-3">
              {[0, 1, 2].map((metric) => (
                <div key={metric} className="flex items-baseline justify-between gap-3">
                  <SkeletonText widths={["w-14"]} className="text-xs" />
                  <SkeletonText widths={["w-8"]} className="font-mono text-sm" />
                </div>
              ))}
            </div>
          </div>
        </Card>
      </div>
    </div>
  );
}
