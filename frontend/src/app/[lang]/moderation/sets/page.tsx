import type { Metadata } from "next";
import { Suspense } from "react";
import { formatModerationDate, ModerationShell, ModerationSkeleton } from "@/components/moderation/ModerationShell";
import { SetReviewHistory } from "@/components/moderation/SetReviewHistory";
import { Badge } from "@/components/ui/Badge";
import { ButtonLink } from "@/components/ui/Button";
import { Card } from "@/components/ui/Card";
import { localizePath } from "@/i18n/config";
import { formatNumber, interpolate } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getSetReviews } from "@/lib/api/setReviews";
import { visitor } from "@/lib/auth/session";
import { requireStaff } from "@/lib/auth/staff";

export async function generateMetadata(): Promise<Metadata> {
  const { moderation } = await getMessages();
  return { title: moderation.sets.title, robots: { index: false, follow: false } };
}

export default async function SetReviewsPage() {
  const { moderation } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <div className="flex flex-col gap-2">
        <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{moderation.sets.title}</h1>
        <p className="leading-relaxed text-muted">{moderation.sets.intro}</p>
      </div>
      <Suspense fallback={<ModerationSkeleton label={moderation.loading} />}>
        <Queue />
      </Suspense>
    </div>
  );
}

async function Queue() {
  await requireStaff();
  const locale = await getLocale();
  const messages = await getMessages();
  const { moderation } = messages;
  const copy = moderation.sets;
  const result = await getSetReviews(await visitor());

  return (
    <ModerationShell locale={locale} copy={moderation} active="sets">
      {!result.ok ? (
        <p className="text-muted">{moderation.unavailable}</p>
      ) : (
        <>
          <section aria-labelledby="pending" className="flex flex-col gap-4">
            <h2 id="pending" className="font-display text-xl font-semibold sm:text-2xl">
              {copy.pending}
            </h2>
            {result.data.pending.length === 0 ? (
              <p className="rounded-xl border border-dashed border-border px-5 py-8 text-center text-sm text-muted">{copy.none}</p>
            ) : (
              <ul className="flex flex-col gap-3">
                {result.data.pending.map((item) => (
                  <li key={item.slug}>
                    <Card className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
                      <div className="flex min-w-0 flex-col gap-2">
                        <p className="font-display text-lg font-semibold wrap-anywhere">{item.title}</p>
                        <div className="flex flex-wrap items-center gap-2">
                          <Badge tone={item.setStatus === "published" ? "success" : "neutral"}>
                            {copy.setStatus[item.setStatus as keyof typeof copy.setStatus] ?? item.setStatus}
                          </Badge>
                          <Badge>{interpolate(copy.counts, { live: formatNumber(locale, item.liveCount), draft: formatNumber(locale, item.draftCount) })}</Badge>
                          {item.publicationRequested && <Badge tone="accent">{copy.publicationRequested}</Badge>}
                          {!item.canReview && <Badge tone="gold">{copy.notYours}</Badge>}
                        </div>
                        <p className="text-sm text-muted wrap-anywhere">
                          {item.submittedBy
                            ? interpolate(copy.submitted, { username: item.submittedBy, date: formatModerationDate(locale, item.submittedAt) })
                            : interpolate(copy.submittedUnknown, { date: formatModerationDate(locale, item.submittedAt) })}
                        </p>
                      </div>
                      <ButtonLink href={localizePath(locale, `/moderation/sets/${item.slug}`)} variant="secondary" className="shrink-0">
                        {copy.review}
                      </ButtonLink>
                    </Card>
                  </li>
                ))}
              </ul>
            )}
          </section>
          <section aria-labelledby="recent" className="flex flex-col gap-4">
            <h2 id="recent" className="font-display text-xl font-semibold sm:text-2xl">
              {copy.recent}
            </h2>
            <SetReviewHistory entries={result.data.recent} locale={locale} messages={messages} showGame />
          </section>
        </>
      )}
    </ModerationShell>
  );
}
