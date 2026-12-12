import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import { Suspense } from "react";
import { ModerationControls } from "@/components/moderation/ModerationControls";
import { formatModerationDate, LogList, ModerationShell, ModerationSkeleton } from "@/components/moderation/ModerationShell";
import { featuredPhotoClasses, ProfilePhoto } from "@/components/profile/ProfilePhoto";
import { cx } from "@/lib/cx";
import { Badge } from "@/components/ui/Badge";
import { Card } from "@/components/ui/Card";
import { localizePath, type Locale } from "@/i18n/config";
import { formatNumber, interpolate } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import { getLocale, getMessages } from "@/i18n/server";
import { getModerationGames, getModerationUser, type ModerationGame } from "@/lib/api/moderation";
import { visitor } from "@/lib/auth/session";
import { requireStaff } from "@/lib/auth/staff";

type Props = PageProps<"/[lang]/moderation/users/[username]">;

export async function generateMetadata(): Promise<Metadata> {
  const { moderation } = await getMessages();
  return { title: moderation.metaTitle, robots: { index: false, follow: false } };
}

export default async function ModerationUserPage({ params }: Props) {
  const { moderation } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{moderation.userTitle}</h1>
      <Suspense fallback={<ModerationSkeleton label={moderation.loading} />}>
        <UserPanel params={params} />
      </Suspense>
    </div>
  );
}

async function UserPanel({ params }: Pick<Props, "params">) {
  await connection();
  const staff = await requireStaff();
  const { username } = await params;
  const locale = await getLocale();
  const { moderation: copy, auth } = await getMessages();
  const context = await visitor();
  const [result, games] = await Promise.all([
    getModerationUser(decodeURIComponent(username), context),
    getModerationGames(decodeURIComponent(username), context),
  ]);
  if (!result.ok && result.status === 404) notFound();
  if (!result.ok) return <p className="text-muted">{copy.unavailable}</p>;

  const user = result.data;
  const { isMuted } = user;
  const canAct = user.username !== staff.username && (staff.role === "admin" || user.role === "player");

  return (
    <ModerationShell locale={locale} copy={copy} active={null}>
      <div className="grid grid-cols-[minmax(0,1fr)] gap-6 lg:grid-cols-[minmax(0,1fr)_22rem] lg:items-start">
        <div className="flex min-w-0 flex-col gap-6">
          <Card className="flex flex-col gap-4 p-5 sm:flex-row">
            <ProfilePhoto avatar={user.avatar} variant="large" label={copy.photoOf.replace("{username}", user.username)} className={cx(featuredPhotoClasses, "self-center sm:self-start")} />
            <div className="flex min-w-0 flex-1 flex-col gap-3">
              <div className="flex flex-wrap items-center gap-2">
                <Link href={localizePath(locale, `/account/${user.username}`)} className="font-display text-xl font-semibold wrap-anywhere hover:text-accent">
                  {user.username}
                </Link>
                <Badge tone={user.role === "player" ? "neutral" : "accent"}>{copy.actions.roles[user.role]}</Badge>
                {!user.isEnabled && <Badge tone="gold">{copy.disabled}</Badge>}
                {isMuted && <Badge tone="gold">{copy.muted}</Badge>}
              </div>
              <dl className="grid gap-1 text-sm sm:grid-cols-[auto_minmax(0,1fr)] sm:gap-x-4">
                <dt className="text-muted">{copy.joined}</dt>
                <dd>{formatModerationDate(locale, user.createdAt)}</dd>
                <dt className="text-muted">{copy.lastActive}</dt>
                <dd>{formatModerationDate(locale, user.lastActivityAt)}</dd>
                <dt className="text-muted">{copy.openReports}</dt>
                <dd>{user.openReports}</dd>
                {isMuted && (
                  <>
                    <dt className="text-muted">{copy.mutedUntil}</dt>
                    <dd>{formatModerationDate(locale, user.mutedUntil!)}</dd>
                  </>
                )}
              </dl>
            </div>
          </Card>
          <section className="flex flex-col gap-3">
            <h2 className="font-display text-xl font-semibold">{copy.unlocks.heading}</h2>
            {games.ok ? <GameList username={user.username} games={games.data} locale={locale} copy={copy} /> : <p className="text-sm text-muted">{copy.unavailable}</p>}
          </section>
          <section className="flex flex-col gap-3">
            <h2 className="font-display text-xl font-semibold">{copy.history}</h2>
            <LogList entries={user.recentActions} locale={locale} copy={copy} />
          </section>
        </div>
        <Card className="flex flex-col gap-2 p-4">
          <h2 className="px-2 font-display text-xl font-semibold">{copy.actionsHeading}</h2>
          <ModerationControls
            target={{ username: user.username, role: user.role, isEnabled: user.isEnabled, isMuted, hasPhoto: !!user.avatar }}
            canAct={canAct}
            isAdmin={staff.role === "admin"}
            labels={copy.actions}
            errors={auth.errors}
          />
        </Card>
      </div>
    </ModerationShell>
  );
}

// The games where the player has achievements, each linking to its review.
function GameList({ username, games, locale, copy }: { username: string; games: ModerationGame[]; locale: Locale; copy: Messages["moderation"] }) {
  if (games.length === 0) return <p className="rounded-xl border border-dashed border-border px-5 py-8 text-center text-sm text-muted">{copy.unlocks.none}</p>;

  return (
    <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
      {games.map((game) => (
        <li key={game.slug} className="flex flex-col gap-2 p-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex min-w-0 flex-col gap-1">
            <p className="flex flex-wrap items-center gap-2 font-semibold">
              <span className="wrap-anywhere">{game.title}</span>
              {game.blocked && <Badge tone="gold">{copy.unlocks.blocked}</Badge>}
            </p>
            <p className="text-sm text-muted">
              {interpolate(copy.unlocks.gameLine, {
                unlocks: formatNumber(locale, game.unlocks),
                hardcore: formatNumber(locale, game.hardcoreUnlocks),
                removals: formatNumber(locale, game.removals),
              })}
            </p>
          </div>
          <Link
            href={localizePath(locale, `/moderation/users/${username}/games/${game.slug}`)}
            className="shrink-0 text-sm font-semibold text-accent underline hover:text-accent-strong"
          >
            {copy.unlocks.review}
          </Link>
        </li>
      ))}
    </ul>
  );
}
