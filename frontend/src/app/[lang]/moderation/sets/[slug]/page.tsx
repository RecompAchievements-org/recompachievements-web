import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { AchievementIcon } from "@/components/game/AchievementIcon";
import { IconTakedown } from "@/components/moderation/IconTakedown";
import { formatModerationDate, ModerationShell, ModerationSkeleton } from "@/components/moderation/ModerationShell";
import { SetReviewHistory } from "@/components/moderation/SetReviewHistory";
import { SetReviewPanel } from "@/components/moderation/SetReviewPanel";
import { Badge } from "@/components/ui/Badge";
import { Card } from "@/components/ui/Card";
import { localizePath, type Locale } from "@/i18n/config";
import { formatNumber, interpolate, plural } from "@/i18n/format";
import { getLocale, getMessages, type Messages } from "@/i18n/server";
import type { AchievementInput, LocalizedText } from "@/lib/api/dev";
import type { AchievementIconUrls } from "@/lib/api/games";
import { getSetReview } from "@/lib/api/setReviews";
import { visitor } from "@/lib/auth/session";
import { requireStaff } from "@/lib/auth/staff";

type Props = PageProps<"/[lang]/moderation/sets/[slug]">;
type Change = "added" | "changed" | "unchanged" | "removed";

export async function generateMetadata(): Promise<Metadata> {
  const { moderation } = await getMessages();
  return { title: moderation.sets.title, robots: { index: false, follow: false } };
}

export default async function SetReviewPage({ params }: Props) {
  const { moderation } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <Suspense fallback={<ModerationSkeleton label={moderation.loading} />}>
        <Review params={params} />
      </Suspense>
    </div>
  );
}

const sameText = (a: LocalizedText, b: LocalizedText) => a.en === b.en && (a.es ?? null) === (b.es ?? null) && (a.pt ?? null) === (b.pt ?? null);

// Whether two versions of an achievement differ in anything players see (order aside).
const sameAchievement = (a: AchievementInput, b: AchievementInput) =>
  sameText(a.title, b.title) &&
  sameText(a.description, b.description) &&
  a.points === b.points &&
  a.rarityTier === b.rarityTier &&
  a.kind === b.kind &&
  (a.progressionStep ?? null) === (b.progressionStep ?? null) &&
  (a.iconKey ?? null) === (b.iconKey ?? null);

async function Review({ params }: Pick<Props, "params">) {
  await requireStaff();
  const { slug } = await params;
  const locale = await getLocale();
  const messages = await getMessages();
  const copy = messages.moderation.sets;
  const result = await getSetReview(slug, await visitor());
  if (!result.ok && result.status === 404) notFound();
  if (!result.ok) return <p className="text-muted">{messages.moderation.unavailable}</p>;

  const review = result.data;
  const draft = review.draft;
  const iconOf = (achievement: AchievementInput) => (achievement.iconKey ? (review.icons[achievement.iconKey] ?? null) : null);
  const liveIcons = review.live.flatMap((achievement) => {
    const icon = iconOf(achievement);
    return icon ? [{ apiKeyName: achievement.apiKeyName, title: achievement.title.en, rarityTier: achievement.rarityTier, icon }] : [];
  });
  const live = new Map(review.live.map((achievement) => [achievement.apiKeyName, achievement]));
  const kept = new Set(draft?.achievements.map((achievement) => achievement.apiKeyName));
  const rows: { achievement: AchievementInput; change: Change; before?: AchievementInput }[] = draft
    ? [
        ...draft.achievements.map((achievement) => {
          const before = live.get(achievement.apiKeyName);
          const change: Change = !before ? "added" : sameAchievement(achievement, before) ? "unchanged" : "changed";
          return { achievement, change, before: change === "changed" ? before : undefined };
        }),
        ...review.live.filter((achievement) => !kept.has(achievement.apiKeyName)).map((achievement) => ({ achievement, change: "removed" as const })),
      ]
    : [];

  return (
    <ModerationShell locale={locale} copy={messages.moderation} active="sets">
      <div className="flex flex-col gap-3">
        <Link href={localizePath(locale, "/moderation/sets")} className="self-start text-sm text-accent underline hover:text-accent-strong">
          {copy.allSets}
        </Link>
        <h1 className="font-display text-3xl font-bold tracking-tight wrap-anywhere sm:text-4xl">{review.title}</h1>
        <p className="text-sm text-muted wrap-anywhere">{interpolate(copy.originalGame, { game: review.originalGame })}</p>
        <div className="flex flex-wrap items-center gap-2">
          <Badge tone={review.setStatus === "published" ? "success" : "neutral"}>{copy.setStatus[review.setStatus as keyof typeof copy.setStatus] ?? review.setStatus}</Badge>
          <Badge>{interpolate(copy.revision, { revision: formatNumber(locale, review.revision) })}</Badge>
          {draft?.status === "in_review" && draft.publicationRequested && <Badge tone="accent">{copy.publicationRequested}</Badge>}
        </div>
        <p className="text-sm text-muted wrap-anywhere">
          {review.developers.length > 0 ? (
            <>
              <span className="font-semibold text-foreground">{copy.developers}:</span> {review.developers.join(", ")}
            </>
          ) : (
            copy.platformTeam
          )}
        </p>
      </div>

      <section aria-labelledby="draft">
        <Card className="flex flex-col gap-5 p-4 sm:p-6">
          <div className="flex flex-col gap-2">
            <h2 id="draft" className="font-display text-xl font-semibold sm:text-2xl">
              {copy.draftHeading}
            </h2>
            {draft?.submittedAt && (
              <p className="text-sm text-muted wrap-anywhere">
                {draft.submittedBy
                  ? interpolate(copy.submitted, { username: draft.submittedBy, date: formatModerationDate(locale, draft.submittedAt) })
                  : interpolate(copy.submittedUnknown, { date: formatModerationDate(locale, draft.submittedAt) })}
              </p>
            )}
          </div>
          <SetReviewPanel
            slug={review.slug}
            waiting={draft?.status === "in_review"}
            canReview={review.canReview}
            preview={review.setStatus === "preview"}
            publicationRequested={draft?.publicationRequested ?? false}
            hasVerifiedBuild={review.hasVerifiedBuild}
            copy={copy}
          />
          {draft?.status === "in_review" ? (
            <>
              <p className="text-sm leading-relaxed text-muted">{copy.draftIntro}</p>
              <ol className="flex flex-col gap-3">
                {rows.map((row) => (
                  <li key={`${row.change}-${row.achievement.apiKeyName}`}>
                    <AchievementCard {...row} iconOf={iconOf} locale={locale} messages={messages} />
                  </li>
                ))}
              </ol>
            </>
          ) : (
            <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{draft?.status === "returned" ? copy.returnedDraft : copy.noDraft}</p>
          )}
        </Card>
      </section>

      <section aria-labelledby="icons">
        <Card className="flex flex-col gap-4 p-4 sm:p-6">
          <div className="flex flex-col gap-2">
            <h2 id="icons" className="font-display text-xl font-semibold sm:text-2xl">
              {copy.icons.heading}
            </h2>
            <p className="text-sm leading-relaxed text-muted">{copy.icons.intro}</p>
          </div>
          <IconTakedown
            slug={review.slug}
            icons={liveIcons}
            labels={copy.icons}
            reasonLabel={messages.moderation.actions.reason}
            workingLabel={messages.moderation.actions.working}
            newTabHint={messages.common.opensInNewTab}
            errors={messages.auth.errors}
          />
        </Card>
      </section>

      <section aria-labelledby="history" className="flex flex-col gap-4">
        <h2 id="history" className="font-display text-xl font-semibold sm:text-2xl">
          {copy.history}
        </h2>
        <SetReviewHistory entries={review.history} locale={locale} messages={messages} />
      </section>
    </ModerationShell>
  );
}

const changeTone = { added: "accent", changed: "gold", unchanged: "neutral", removed: "legendary" } as const;

function AchievementCard({
  achievement,
  change,
  before,
  iconOf,
  locale,
  messages,
}: {
  achievement: AchievementInput;
  change: Change;
  before?: AchievementInput;
  iconOf: (achievement: AchievementInput) => AchievementIconUrls | null;
  locale: Locale;
  messages: Messages;
}) {
  const copy = messages.moderation.sets;
  return (
    <div className={`flex flex-col gap-2 rounded-xl border p-4 ${change === "removed" ? "border-danger/50" : "border-border"}`}>
      <div className="flex flex-wrap items-center gap-2">
        <Badge tone={changeTone[change]}>{copy.changes[change]}</Badge>
        <span className="font-mono text-xs text-subtle wrap-anywhere" translate="no">
          {achievement.apiKeyName}
        </span>
      </div>
      <Version achievement={achievement} icon={iconOf(achievement)} locale={locale} messages={messages} />
      {before && (
        <div className="mt-1 flex flex-col gap-2 border-l-2 border-border pl-3 text-muted">
          <p className="text-xs font-semibold tracking-wide uppercase">{copy.before}</p>
          <Version achievement={before} icon={iconOf(before)} locale={locale} messages={messages} />
        </div>
      )}
    </div>
  );
}

// One version of an achievement: its icon, its text in every language it has, and how it scores.
function Version({
  achievement,
  icon,
  locale,
  messages,
}: {
  achievement: AchievementInput;
  icon: AchievementIconUrls | null;
  locale: Locale;
  messages: Messages;
}) {
  const languages = messages.dev.languages;
  const translations = (["es", "pt"] as const).filter((language) => achievement.title[language] || achievement.description[language]);
  return (
    <div className="flex flex-col gap-2">
      <div className="flex items-start gap-3">
        <AchievementIcon icon={icon} rarityTier={achievement.rarityTier} className="size-16 text-2xl" />
        <div className="min-w-0">
          <p className="font-semibold wrap-anywhere" lang="en">
            {achievement.title.en}
          </p>
          <p className="text-sm leading-relaxed text-muted wrap-anywhere" lang="en">
            {achievement.description.en}
          </p>
        </div>
      </div>
      {translations.map((language) => (
        <div key={language} className="text-sm">
          <p className="text-xs text-subtle">{languages[language]}</p>
          <p className="wrap-anywhere" lang={language}>
            {achievement.title[language] ?? achievement.title.en}
          </p>
          <p className="text-muted wrap-anywhere" lang={language}>
            {achievement.description[language] ?? achievement.description.en}
          </p>
        </div>
      ))}
      <div className="flex flex-wrap items-center gap-2">
        <Badge tone={achievement.rarityTier}>{messages.rarity[achievement.rarityTier]}</Badge>
        <Badge>{plural(locale, achievement.points, messages.achievement.points)}</Badge>
        <Badge>{messages.dev.set.kinds[achievement.kind]}</Badge>
        {achievement.progressionStep !== null && <Badge>{interpolate(messages.moderation.sets.step, { step: formatNumber(locale, achievement.progressionStep) })}</Badge>}
      </div>
    </div>
  );
}
