import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense, type ReactNode } from "react";
import { AdminKeysPanel } from "@/components/admin/AdminKeysPanel";
import { adminDate, AdminLogList, AdminSkeleton } from "@/components/admin/AdminShell";
import { DevelopersPanel } from "@/components/admin/DevelopersPanel";
import { GameForm } from "@/components/admin/GameForm";
import { ReadyPanel } from "@/components/admin/ReadyPanel";
import { SectionHeading } from "@/components/dev/DevParts";
import { consoleName } from "@/components/game/names";
import { ButtonLink } from "@/components/ui/Button";
import { Card } from "@/components/ui/Card";
import { localizePath } from "@/i18n/config";
import { getLocale, getMessages } from "@/i18n/server";
import { getAdminGame, originalPlatforms } from "@/lib/api/admin";
import { visitor } from "@/lib/auth/session";
import { requireAdmin } from "@/lib/auth/staff";

type Props = PageProps<"/[lang]/admin/games/[slug]">;

export async function generateMetadata(): Promise<Metadata> {
  const { admin } = await getMessages();
  return { title: admin.metaTitle, robots: { index: false, follow: false } };
}

export default async function AdminGamePage({ params }: Props) {
  const { admin } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8 px-4 py-12 sm:px-6 sm:py-16">
      <Suspense fallback={<AdminSkeleton label={admin.loading} />}>
        <AdminGame params={params} />
      </Suspense>
    </div>
  );
}

async function AdminGame({ params }: Pick<Props, "params">) {
  await requireAdmin();
  const { slug } = await params;
  const locale = await getLocale();
  const { admin: copy } = await getMessages();

  const result = await getAdminGame(slug, await visitor());
  if (!result.ok && result.status === 404) notFound();
  if (!result.ok) return <p className="text-muted">{copy.unavailable}</p>;

  const game = result.data;
  const sections = [
    { id: "ready", title: copy.ready.heading },
    { id: "identity", title: copy.identity.heading },
    { id: "developers", title: copy.developers.heading },
    { id: "keys", title: copy.keys.heading },
    { id: "recent", title: copy.log.recent },
  ];

  return (
    <>
      <div className="flex flex-col gap-4">
        <Link href={localizePath(locale, "/admin")} className="self-start text-sm text-accent underline hover:text-accent-strong">
          {copy.game.allGames}
        </Link>
        <h1 className="font-display text-3xl font-bold tracking-tight wrap-anywhere sm:text-4xl">{game.title}</h1>
        <p className="font-mono text-sm text-subtle wrap-anywhere" translate="no">
          {game.slug}
        </p>
        {game.achievementCount === 0 && <p className="rounded-lg border border-gold/50 px-4 py-3 text-sm text-gold">{copy.game.hiddenNote}</p>}
        <div className="flex flex-col gap-3 sm:flex-row">
          {game.achievementCount > 0 && (
            <ButtonLink href={localizePath(locale, `/games/${game.slug}`)} variant="secondary">
              {copy.game.viewPublic}
            </ButtonLink>
          )}
          <ButtonLink href={localizePath(locale, `/dev/games/${game.slug}`)} variant="secondary">
            {copy.game.openPortal}
          </ButtonLink>
        </div>
        <nav aria-label={copy.game.sections} className="flex flex-wrap gap-x-4 gap-y-1 border-t border-border pt-4 text-sm">
          {sections.map((section) => (
            <a key={section.id} href={`#${section.id}`} className="inline-flex min-h-11 items-center text-muted hover:text-foreground">
              {section.title}
            </a>
          ))}
        </nav>
      </div>

      <Section id="ready" title={copy.ready.heading} intro={copy.ready.intro}>
        <ReadyPanel
          slug={game.slug}
          readySince={game.readyAt ? adminDate(locale, game.readyAt) : null}
          published={game.setStatus === "published"}
          hasVerifiedBuild={game.hasVerifiedBuild}
          copy={copy}
        />
      </Section>
      <Section id="identity" title={copy.identity.heading} intro={copy.identity.intro}>
        <GameForm game={game} copy={copy} consoles={originalPlatforms.map((id) => ({ id, name: consoleName(id) }))} />
      </Section>
      <Section id="developers" title={copy.developers.heading} intro={copy.developers.intro}>
        <DevelopersPanel
          slug={game.slug}
          developers={game.developers.map((developer) => ({ username: developer.username, addedBy: developer.addedBy, addedText: adminDate(locale, developer.addedAt) }))}
          locale={locale}
          copy={copy}
        />
      </Section>
      <Section id="keys" title={copy.keys.heading} intro={copy.keys.intro}>
        <AdminKeysPanel
          slug={game.slug}
          keys={game.keys.map((key) => ({
            keyId: key.keyId,
            createdBy: key.createdBy,
            retiredBy: key.retiredBy,
            createdText: adminDate(locale, key.createdAt),
            retiredText: key.retiredAt ? adminDate(locale, key.retiredAt) : null,
          }))}
          copy={copy}
        />
      </Section>
      <section aria-labelledby="recent" className="flex flex-col gap-4">
        <SectionHeading id="recent" title={copy.log.recent} intro={copy.log.intro}>
          <Link href={localizePath(locale, "/admin/log")} className="text-sm text-accent underline hover:text-accent-strong">
            {copy.nav.log}
          </Link>
        </SectionHeading>
        <AdminLogList entries={game.recentActions} locale={locale} copy={copy} />
      </section>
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
