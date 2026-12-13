import type { Metadata } from "next";
import Link from "next/link";
import { notFound, redirect } from "next/navigation";
import { Suspense, type ReactNode } from "react";
import { BuildsPanel } from "@/components/dev/BuildsPanel";
import { DetailsForm } from "@/components/dev/DetailsForm";
import { SectionHeading } from "@/components/dev/DevParts";
import { DraftEditor } from "@/components/dev/DraftEditor";
import { KeysPanel } from "@/components/dev/KeysPanel";
import { ModsEditor, PresenceTemplatesEditor, TogglesEditor } from "@/components/dev/ListEditors";
import { ButtonLink } from "@/components/ui/Button";
import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { localizePath, type Locale } from "@/i18n/config";
import { formatDate } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getDevGame } from "@/lib/api/dev";
import { getCurrentAccount, visitor } from "@/lib/auth/session";

type Props = PageProps<"/[lang]/dev/games/[slug]">;

export async function generateMetadata(): Promise<Metadata> {
  const { dev } = await getMessages();
  return { title: dev.metaTitle, robots: { index: false, follow: false } };
}

export default async function DevGamePage({ params }: Props) {
  const { dev } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8 px-4 py-12 sm:px-6 sm:py-16">
      <Suspense fallback={<DevGameSkeleton label={dev.loading} />}>
        <DevGame params={params} />
      </Suspense>
    </div>
  );
}

const shortDate = (locale: Locale, value: string) => formatDate(locale, new Date(value), { dateStyle: "medium", timeZone: "UTC" });

async function DevGame({ params }: Pick<Props, "params">) {
  const { slug } = await params;
  const locale = await getLocale();
  const messages = await getMessages();
  const copy = messages.dev;
  if (!(await getCurrentAccount())) redirect(localizePath(locale, "/sign-in"));

  const result = await getDevGame(slug, await visitor());
  if (!result.ok && result.status === 404) notFound();
  if (!result.ok) return <p className="text-muted">{copy.unavailable}</p>;

  const game = result.data;
  const sections = [
    { id: "details", title: copy.details.heading },
    { id: "set", title: copy.set.heading },
    { id: "builds", title: copy.builds.heading },
    { id: "toggles", title: copy.toggles.heading },
    { id: "mods", title: copy.mods.heading },
    { id: "presence", title: copy.presence.heading },
    { id: "keys", title: copy.keys.heading },
  ];

  return (
    <>
      <div className="flex flex-col gap-4">
        <Link href={localizePath(locale, "/dev")} className="self-start text-sm text-accent underline hover:text-accent-strong">
          {copy.allGames}
        </Link>
        <h1 className="font-display text-3xl font-bold tracking-tight wrap-anywhere sm:text-4xl">{game.title}</h1>
        <p className="text-sm text-muted">
          {game.developers.length > 0 ? (
            <>
              <span className="font-semibold text-foreground">{copy.developersLabel}:</span> {game.developers.join(", ")}
            </>
          ) : (
            copy.platformTeam
          )}
        </p>
        <ButtonLink href={localizePath(locale, `/games/${game.slug}`)} variant="secondary" className="w-full sm:w-auto sm:self-start">
          {copy.viewPublic}
        </ButtonLink>
        <nav aria-label={copy.sections} className="flex flex-wrap gap-x-4 gap-y-1 border-t border-border pt-4 text-sm">
          {sections.map((section) => (
            <a key={section.id} href={`#${section.id}`} className="inline-flex min-h-11 items-center text-muted hover:text-foreground">
              {section.title}
            </a>
          ))}
        </nav>
      </div>

      <Section id="details" title={copy.details.heading} intro={copy.details.intro}>
        <DetailsForm slug={game.slug} details={game.details} copy={copy} />
      </Section>
      <Section id="set" title={copy.set.heading} intro={copy.set.intro}>
        <DraftEditor
          slug={game.slug}
          set={game.set}
          copy={copy}
          rarityNames={messages.rarity}
          dateText={game.set.draft?.submittedAt ? shortDate(locale, game.set.draft.submittedAt) : null}
          hasVerifiedBuild={game.builds.some((build) => build.retiredAt === null)}
          locale={locale}
        />
      </Section>
      <Section id="builds" title={copy.builds.heading} intro={copy.builds.intro}>
        <BuildsPanel
          slug={game.slug}
          builds={game.builds.map((build) => ({ ...build, addedText: shortDate(locale, build.createdAt) }))}
          published={game.set.status === "published"}
          copy={copy}
        />
      </Section>
      <Section id="toggles" title={copy.toggles.heading} intro={copy.toggles.intro}>
        <TogglesEditor slug={game.slug} toggles={game.toggles} copy={copy} />
      </Section>
      <Section id="mods" title={copy.mods.heading} intro={copy.mods.intro}>
        <ModsEditor slug={game.slug} mods={game.mods} copy={copy} />
      </Section>
      <Section id="presence" title={copy.presence.heading} intro={copy.presence.intro}>
        <PresenceTemplatesEditor
          slug={game.slug}
          gameTitle={game.title}
          templates={game.presenceTemplates}
          copy={copy}
          languages={copy.languages}
          withText={messages.profile.presence.withText}
        />
      </Section>
      <Section id="keys" title={copy.keys.heading} intro={copy.keys.intro}>
        <KeysPanel
          slug={game.slug}
          gameId={game.id}
          keys={game.keys.map((key) => ({
            ...key,
            createdText: shortDate(locale, key.createdAt),
            retiredText: key.retiredAt ? shortDate(locale, key.retiredAt) : null,
          }))}
          copy={copy}
        />
      </Section>
    </>
  );
}

function Section({ id, title, intro, children }: { id: string; title: string; intro: string; children: ReactNode }) {
  return (
    <section aria-labelledby={id}>
      <Card className="flex flex-col gap-5 p-4 sm:p-6">
        <SectionHeading id={id} title={title} intro={intro} />
        {children}
      </Card>
    </section>
  );
}

function DevGameSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-8">
      <div className="flex flex-col gap-4">
        <SkeletonText widths={["w-28"]} className="text-sm" />
        <SkeletonText widths={["w-64"]} className="font-display text-3xl sm:text-4xl" />
        <SkeletonText widths={["w-48"]} className="text-sm" />
        <Skeleton className="h-11 w-full rounded-lg sm:w-44" />
      </div>
      {[0, 1].map((index) => (
        <Card key={index} className="flex flex-col gap-5 p-4 sm:p-6">
          <SkeletonText widths={["w-40"]} className="font-display text-xl sm:text-2xl" />
          <SkeletonText widths={["w-full", "w-2/3"]} className="text-sm" />
          <Skeleton className="h-24 w-full rounded-lg" />
        </Card>
      ))}
    </div>
  );
}
