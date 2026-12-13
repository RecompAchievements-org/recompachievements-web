import Link from "next/link";
import { connection } from "next/server";
import { Skeleton } from "@/components/ui/Skeleton";
import { VerifiedIcon } from "@/components/ui/VerifiedIcon";
import { localizePath } from "@/i18n/config";
import { getLocale, getMessages } from "@/i18n/server";
import { getGames } from "@/lib/api/games";
import { cx } from "@/lib/cx";
import { GameList } from "./GameGrid";

const filterLink = "inline-flex min-h-11 items-center gap-2 rounded-full border px-4 text-sm font-semibold transition-colors";

/** The /games directory: every listed game, or only the Ready to Play ones with `?show=ready`.
 *  The filter is plain links, so it works without JavaScript and a filtered view can be shared.
 *  Render it inside <Suspense> with GameDirectoryFiltersSkeleton above the grid's skeleton.
**/
export async function GameDirectory({ show }: { show: Promise<string | string[] | undefined> }) {
  await connection();
  const readyOnly = (await show) === "ready";
  const locale = await getLocale();
  const { games: text } = await getMessages();

  let games;
  try {
    games = await getGames(locale);
  } catch (error) {
    console.error("Game list unavailable", error);
    return <p className="text-muted">{text.unavailable}</p>;
  }

  const ready = games.filter((game) => game.readyAt);
  const shown = readyOnly ? ready : games;
  const base = localizePath(locale, "/games");

  return (
    <div className="flex flex-col gap-6">
      <nav aria-label={text.filter.label}>
        <ul className="flex flex-wrap gap-2">
          <li>
            <Link
              href={base}
              aria-current={readyOnly ? undefined : "page"}
              className={cx(filterLink, readyOnly ? "border-border text-muted hover:border-border-strong hover:text-foreground" : "border-accent bg-accent/15 text-foreground")}
            >
              {text.filter.all}
              <span className="text-muted tabular-nums">{games.length}</span>
            </Link>
          </li>
          <li>
            <Link
              href={`${base}?show=ready`}
              aria-current={readyOnly ? "page" : undefined}
              className={cx(filterLink, readyOnly ? "border-success bg-success/15 text-foreground" : "border-border text-muted hover:border-success/60 hover:text-foreground")}
            >
              <VerifiedIcon className="size-4" />
              {text.filter.ready}
              <span className="text-muted tabular-nums">{ready.length}</span>
            </Link>
          </li>
        </ul>
      </nav>
      {shown.length > 0 ? <GameList games={shown} /> : <p className="text-muted">{text.filter.noneReady}</p>}
    </div>
  );
}

// The filter links' placeholders above the grid's, so nothing moves when the list arrives.
export function GameDirectoryFiltersSkeleton() {
  return (
    <div className="flex flex-wrap gap-2">
      <Skeleton className="h-11 w-32 rounded-full" />
      <Skeleton className="h-11 w-44 rounded-full" />
    </div>
  );
}
