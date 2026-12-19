import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import { Suspense } from "react";
import { formatModerationDate, ModerationShell, ModerationSkeleton } from "@/components/moderation/ModerationShell";
import { UnlockReview, type ShownGameDetail } from "@/components/moderation/UnlockReview";
import { Card } from "@/components/ui/Card";
import { localizePath } from "@/i18n/config";
import { getLocale, getMessages } from "@/i18n/server";
import { getModerationGame } from "@/lib/api/moderation";
import { visitor } from "@/lib/auth/session";
import { requireStaff } from "@/lib/auth/staff";

type Props = PageProps<"/[lang]/moderation/users/[username]/games/[slug]">;

const idPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export async function generateMetadata(): Promise<Metadata> {
  const { moderation } = await getMessages();
  return { title: moderation.metaTitle, robots: { index: false, follow: false } };
}

export default async function UnlockReviewPage({ params, searchParams }: Props) {
  const { moderation } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{moderation.unlocks.title}</h1>
      <Suspense fallback={<ModerationSkeleton label={moderation.loading} />}>
        <ReviewPanel params={params} searchParams={searchParams} />
      </Suspense>
    </div>
  );
}

// A report opened from the queue (?report=…) is resolved by the action taken here.
async function ReviewPanel({ params, searchParams }: Pick<Props, "params" | "searchParams">) {
  await connection();
  const staff = await requireStaff();
  const { username, slug } = await params;
  const { report } = await searchParams;
  const reportId = typeof report === "string" && idPattern.test(report) ? report : null;
  const locale = await getLocale();
  const { moderation: copy, auth, profile } = await getMessages();
  const result = await getModerationGame(decodeURIComponent(username), slug, locale, await visitor());
  if (!result.ok && result.status === 404) notFound();
  if (!result.ok) return <p className="text-muted">{copy.unavailable}</p>;

  const game = result.data;
  const date = (value: string) => formatModerationDate(locale, value);
  // When the current medal's tier was reached.
  const medalAt = game.medal && { platinum: game.medal.platinumAt, gold: game.medal.goldAt, silver: game.medal.silverAt }[game.medal.tier];
  const sessionNumbers = new Map(game.sessions.map((session, index) => [session.id, game.sessions.length - index]));
  const detail: ShownGameDetail = {
    ...game,
    block: game.block && { moderatorUsername: game.block.moderatorUsername, reason: game.block.reason, createdText: date(game.block.createdAt) },
    medal: game.medal && { tier: game.medal.tier, reachedText: medalAt ? date(medalAt) : null },
    unlocks: game.unlocks.map((unlock) => ({
      ...unlock,
      earnedText: date(unlock.softcoreUnlockedAt),
      hardcoreText: unlock.hardcoreUnlockedAt && date(unlock.hardcoreUnlockedAt),
      sessionNumber: (unlock.sessionId && sessionNumbers.get(unlock.sessionId)) || null,
    })),
    sessions: game.sessions.map((session) => ({
      ...session,
      number: sessionNumbers.get(session.id)!,
      startedText: date(session.startedAt),
      endedText: session.endedAt && date(session.endedAt),
      downgradedText: session.downgradedAt && date(session.downgradedAt),
    })),
    removals: game.removals.map((removal) => ({
      ...removal,
      removedText: date(removal.removedAt),
      originalText: date(removal.softcoreUnlockedAt),
      restoredText: removal.restoredAt && date(removal.restoredAt),
    })),
  };
  const canAct = game.username !== staff.username && (staff.role === "admin" || game.role === "player");

  return (
    <ModerationShell locale={locale} copy={copy} active={null}>
      <Card className="flex flex-col gap-5 p-5">
        <div className="flex flex-col gap-1">
          <h2 className="font-display text-xl font-semibold wrap-anywhere">{game.title}</h2>
          <Link href={localizePath(locale, `/moderation/users/${game.username}`)} className="self-start text-sm font-semibold text-accent underline hover:text-accent-strong">
            {`${copy.unlocks.back}: ${game.username}`}
          </Link>
        </div>
        {!canAct && <p className="text-sm text-muted">{copy.actions.notAllowed}</p>}
        <UnlockReview
          detail={detail}
          reportId={reportId}
          canAct={canAct}
          labels={copy.unlocks}
          reasonLabel={copy.actions.reason}
          reasonShared={copy.actions.reasonShared}
          doneLabel={copy.actions.done}
          cancelLabel={copy.report.cancel}
          deletedAccount={copy.deletedAccount}
          tierNames={profile.medalTiers}
          errors={auth.errors}
        />
      </Card>
    </ModerationShell>
  );
}
