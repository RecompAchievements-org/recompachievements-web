import type { Metadata } from "next";
import { Suspense, type ReactNode } from "react";
import Link from "next/link";
import { GameLogList, LogList, ModerationShell, ModerationSkeleton } from "@/components/moderation/ModerationShell";
import { ButtonLink } from "@/components/ui/Button";
import { localizePath } from "@/i18n/config";
import { getLocale, getMessages } from "@/i18n/server";
import { getGameModerationLog, getPlayerModerationLog } from "@/lib/api/moderation";
import { visitor } from "@/lib/auth/session";
import { requireStaff } from "@/lib/auth/staff";
import { cx } from "@/lib/cx";

const filterLink = "inline-flex min-h-11 items-center rounded-full border px-4 text-sm font-semibold transition-colors";

export async function generateMetadata(): Promise<Metadata> {
  const { moderation } = await getMessages();
  return { title: moderation.log, robots: { index: false, follow: false } };
}

export default async function ModerationLogPage({ searchParams }: PageProps<"/[lang]/moderation/log">) {
  const { moderation } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{moderation.log}</h1>
      <Suspense fallback={<ModerationSkeleton label={moderation.loading} />}>
        <Log searchParams={searchParams} />
      </Suspense>
    </div>
  );
}

/** The audit log in two categories: players (accounts, photos, comments, unlocks) and games
 *  (`?category=games`: actions on a game's content, such as icon takedowns). The switch is plain
 *  links, so it works without JavaScript, and "Older" keeps the category.
**/
async function Log({ searchParams }: Pick<PageProps<"/[lang]/moderation/log">, "searchParams">) {
  await requireStaff();
  const locale = await getLocale();
  const { moderation: copy } = await getMessages();
  const { before, category } = await searchParams;
  const games = category === "games";
  const cursor = typeof before === "string" ? before : null;
  const session = await visitor();
  const path = localizePath(locale, "/moderation/log");
  const categoryPath = (gamesCategory: boolean) => (gamesCategory ? `${path}?category=games` : path);
  const older = (nextCursor: string | null) =>
    nextCursor && (
      <ButtonLink href={`${categoryPath(games)}${games ? "&" : "?"}before=${encodeURIComponent(nextCursor)}`} variant="secondary" className="self-center">
        {copy.older}
      </ButtonLink>
    );
  const unavailable = <p className="text-muted">{copy.unavailable}</p>;
  let entries: ReactNode;
  if (games) {
    const result = await getGameModerationLog(cursor, locale, session);
    entries = result.ok ? (
      <>
        <GameLogList entries={result.data.actions} locale={locale} copy={copy} />
        {older(result.data.nextCursor)}
      </>
    ) : (
      unavailable
    );
  } else {
    const result = await getPlayerModerationLog(cursor, session);
    entries = result.ok ? (
      <>
        <LogList entries={result.data.actions} locale={locale} copy={copy} />
        {older(result.data.nextCursor)}
      </>
    ) : (
      unavailable
    );
  }

  return (
    <ModerationShell locale={locale} copy={copy} active="log">
      <nav aria-label={copy.logCategories.label}>
        <ul className="flex flex-wrap gap-2">
          {[false, true].map((gamesCategory) => (
            <li key={String(gamesCategory)}>
              <Link
                href={categoryPath(gamesCategory)}
                aria-current={games === gamesCategory ? "page" : undefined}
                className={cx(
                  filterLink,
                  games === gamesCategory
                    ? "border-accent bg-accent/15 text-foreground"
                    : "border-border text-muted hover:border-border-strong hover:text-foreground",
                )}
              >
                {gamesCategory ? copy.logCategories.games : copy.logCategories.players}
              </Link>
            </li>
          ))}
        </ul>
      </nav>
      {entries}
    </ModerationShell>
  );
}
