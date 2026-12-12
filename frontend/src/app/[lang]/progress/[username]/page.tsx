import type { Metadata } from "next";
import { notFound, unstable_rethrow } from "next/navigation";
import { Suspense, type ReactNode } from "react";
import { ReportButton } from "@/components/moderation/ReportButton";
import { ProgressRow } from "@/components/progress/ProgressRow";
import { ProfilePhoto } from "@/components/profile/ProfilePhoto";
import { ExternalLink } from "@/components/ui/ExternalLink";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { formatNumber, interpolate } from "@/i18n/format";
import { rich } from "@/i18n/rich";
import { getLocale, getMessages } from "@/i18n/server";
import { getPublicPlayer, type PlayerAvatar } from "@/lib/api/accounts";
import { completionPercent, getPlayerProgress, type PlayerProgress } from "@/lib/api/progress";
import { getCurrentAccount } from "@/lib/auth/session";
import { getClientIp } from "@/lib/clientIp";

type Props = PageProps<"/[lang]/progress/[username]">;

// Out of search results, like the profile it belongs to.
export async function generateMetadata(): Promise<Metadata> {
  const { progress } = await getMessages();
  return { title: progress.metaTitle, robots: { index: false, follow: false } };
}

export default async function ProgressPage({ params }: Props) {
  const { progress } = await getMessages();

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <Suspense fallback={<ProgressSkeleton label={progress.loading} />}>
        <ProgressPanel params={params} />
      </Suspense>
    </div>
  );
}

async function ProgressPanel({ params }: Pick<Props, "params">) {
  const { username } = await params;
  const locale = await getLocale();
  const messages = await getMessages();
  const { progress: text } = messages;

  // Sent with the visitor's IP and never cached: a disabled player disappears at once.
  let player: string;
  let avatar: PlayerAvatar | null;
  let progress: PlayerProgress;
  try {
    const context = { clientIp: await getClientIp() };
    const result = await getPublicPlayer(decodeURIComponent(username), locale, context);
    if (!result.ok && result.status === 404) notFound();
    if (!result.ok) throw new Error(`Loading the player failed with status ${result.status}.`);
    player = result.data.username;
    avatar = result.data.avatar;
    const loaded = await getPlayerProgress(player, locale, context);
    if (!loaded.ok) throw new Error(`Loading progress failed with status ${loaded.status}.`);
    progress = loaded.data;
  } catch (error) {
    unstable_rethrow(error);
    console.error("Completion progress unavailable", error);
    return <p className="text-muted">{text.unavailable}</p>;
  }

  const rows = progress.games;
  // Signed-in players can report someone else's achievements in a game.
  const viewer = await getCurrentAccount();
  const canReport = viewer !== null && viewer.username !== player;
  const { moderation, auth } = messages;
  const reportLabels = { ...moderation.report, reasons: moderation.reasons };
  const average = rows.length ? Math.floor(rows.reduce((sum, row) => sum + completionPercent(row), 0) / rows.length) : 0;

  return (
    <>
      <header className="flex items-center gap-4">
        <ProfilePhoto avatar={avatar} label={text.photoAlt} className="size-16 rounded-lg sm:size-20" />
        <h1 className="min-w-0 font-display text-3xl font-bold tracking-tight wrap-anywhere sm:text-4xl">
          {interpolate(text.title, { username: player })}
        </h1>
      </header>

      <dl className="grid gap-3 sm:grid-cols-3">
        <Stat tone="completion" label={text.averageCompletion}>{`${formatNumber(locale, average)}%`}</Stat>
        <Stat tone="achievements" label={text.achievementsUnlocked}>{formatNumber(locale, progress.unlocked)}</Stat>
        <Stat tone="points" label={text.pointsEarned}>{formatNumber(locale, progress.points)}</Stat>
      </dl>

      <section aria-labelledby="progress-games" className="flex flex-col gap-3">
        <h2 id="progress-games" className="font-display text-xl font-semibold">
          {text.gamesHeading}
        </h2>
        {rows.length === 0 ? (
          <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-subtle">{text.noGames}</p>
        ) : (
          <ul className="flex flex-col gap-3">
            {rows.map((row) => (
              <ProgressRow
                key={row.game.slug}
                row={row}
                locale={locale}
                messages={messages}
                action={
                  canReport && (
                    <ReportButton
                      username={player}
                      targets={["achievements"]}
                      gameSlug={row.game.slug}
                      labels={reportLabels}
                      errors={auth.errors}
                      accessibleLabel={interpolate(moderation.report.gameButton, { game: row.game.title })}
                      className="text-sm font-semibold text-danger hover:underline"
                    />
                  )
                }
              />
            ))}
          </ul>
        )}
      </section>

      <p className="text-sm text-muted">
        {rich(messages.home.artSource, {
          source: (
            <ExternalLink href="https://www.steamgriddb.com/" className="text-foreground underline hover:text-accent">
              <span translate="no">SteamGridDB</span>
            </ExternalLink>
          ),
        })}
      </p>
    </>
  );
}

/** A summary tile in the home page's stats style: a faint tint of its color, a line icon beside the
 *  label, and the number in the same color. A row on phones, the number above the label from `sm`.
**/
const statTones = {
  completion: {
    tile: "border-success/25 from-success/10",
    text: "text-success",
    path: "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 3v9l6.4 6.4",
  },
  achievements: {
    tile: "border-rarity-epic/25 from-rarity-epic/10",
    text: "text-rarity-epic",
    path: "M8 4h8v5a4 4 0 0 1-8 0zM8 6H5a3 3 0 0 0 3 4M16 6h3a3 3 0 0 1-3 4M12 13v4M9 20h6M10 17h4",
  },
  points: {
    tile: "border-gold/25 from-gold/10",
    text: "text-gold",
    path: "M12 3.5l2.6 5.3 5.9.9-4.25 4.1 1 5.8L12 16.9l-5.25 2.7 1-5.8L3.5 9.7l5.9-.9z",
  },
} as const;
const statTileClasses =
  "flex items-center justify-between gap-3 rounded-xl border bg-surface bg-linear-to-br to-transparent px-4 py-3 sm:flex-col-reverse sm:items-start sm:justify-end sm:gap-1 sm:py-4";

function Stat({ tone, label, children }: { tone: keyof typeof statTones; label: string; children: ReactNode }) {
  const style = statTones[tone];
  return (
    <div className={`${statTileClasses} ${style.tile}`}>
      <dt className="flex min-w-0 items-start gap-1.5 text-sm text-muted">
        <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" className={`mt-0.5 size-4 shrink-0 ${style.text}`}>
          <path d={style.path} />
        </svg>
        <span className="min-w-0">{label}</span>
      </dt>
      <dd className={`font-mono text-2xl font-semibold ${style.text}`}>{children}</dd>
    </div>
  );
}

// Same layout as the loaded page, so nothing shifts when it arrives.
function ProgressSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-6">
      <div className="flex items-center gap-4">
        <Skeleton className="size-16 shrink-0 rounded-lg sm:size-20" />
        <SkeletonText widths={["w-64 max-w-full"]} className="min-w-0 flex-1 font-display text-3xl sm:text-4xl" />
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        {[0, 1, 2].map((index) => (
          <Skeleton key={index} className="h-[3.625rem] rounded-xl sm:h-[5.625rem]" />
        ))}
      </div>
      <SkeletonText widths={["w-24"]} className="font-display text-xl" />
      <div className="flex flex-col gap-3">
        {[0, 1, 2, 3].map((index) => (
          <Skeleton key={index} className="h-[6.5rem] rounded-xl" />
        ))}
      </div>
    </div>
  );
}
