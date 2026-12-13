import type { Metadata } from "next";
import { Suspense } from "react";
import { AdminShell, AdminSkeleton } from "@/components/admin/AdminShell";
import { CreateGameForm } from "@/components/admin/CreateGameForm";
import { SectionHeading } from "@/components/dev/DevParts";
import { consoleName, platformName } from "@/components/game/names";
import { Badge } from "@/components/ui/Badge";
import { ButtonLink } from "@/components/ui/Button";
import { Card } from "@/components/ui/Card";
import { VerifiedIcon } from "@/components/ui/VerifiedIcon";
import { localizePath } from "@/i18n/config";
import { formatNumber, interpolate, plural } from "@/i18n/format";
import { getLocale, getMessages } from "@/i18n/server";
import { getAdminGames, originalPlatforms } from "@/lib/api/admin";
import { gamePlatforms } from "@/lib/api/dev";
import { visitor } from "@/lib/auth/session";
import { requireAdmin } from "@/lib/auth/staff";

export async function generateMetadata(): Promise<Metadata> {
  const { admin } = await getMessages();
  return { title: admin.metaTitle, robots: { index: false, follow: false } };
}

export default async function AdminPage() {
  const { admin } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <div className="flex flex-col gap-2">
        <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{admin.title}</h1>
        <p className="leading-relaxed text-muted">{admin.intro}</p>
      </div>
      <Suspense fallback={<AdminSkeleton label={admin.loading} />}>
        <Games />
      </Suspense>
    </div>
  );
}

async function Games() {
  await requireAdmin();
  const locale = await getLocale();
  const messages = await getMessages();
  const copy = messages.admin;
  const result = await getAdminGames(await visitor());

  return (
    <AdminShell locale={locale} copy={copy} active="games">
      <section aria-labelledby="admin-games" className="flex flex-col gap-4">
        <h2 id="admin-games" className="font-display text-xl font-semibold sm:text-2xl">
          {copy.games.heading}
        </h2>
        {!result.ok ? (
          <p className="text-muted">{copy.unavailable}</p>
        ) : result.data.length === 0 ? (
          <p className="rounded-xl border border-dashed border-border px-5 py-8 text-center text-sm text-muted">{copy.games.none}</p>
        ) : (
          <ul className="flex flex-col gap-3">
            {result.data.map((game) => (
              <li key={game.slug}>
                <Card className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
                  <div className="flex min-w-0 flex-col gap-2">
                    <p className="font-display text-lg font-semibold wrap-anywhere">{game.title}</p>
                    <p className="font-mono text-xs text-subtle wrap-anywhere" translate="no">
                      {game.slug}
                    </p>
                    <div className="flex flex-wrap items-center gap-2">
                      <Badge tone={game.setStatus === "published" ? "success" : "neutral"}>
                        {copy.setStatus[game.setStatus as keyof typeof copy.setStatus] ?? game.setStatus}
                      </Badge>
                      {game.achievementCount > 0 ? (
                        <Badge>{plural(locale, game.achievementCount, messages.games.achievementCount)}</Badge>
                      ) : (
                        <Badge tone="gold">{copy.games.hidden}</Badge>
                      )}
                      {game.readyAt && (
                        <Badge tone="success">
                          <VerifiedIcon className="size-3.5" />
                          {copy.games.ready}
                        </Badge>
                      )}
                      {game.featured && <Badge tone="accent">{copy.games.featured}</Badge>}
                      {game.featured && <Badge>{interpolate(copy.games.sliderOrder, { order: formatNumber(locale, game.sliderOrder) })}</Badge>}
                    </div>
                    <p className="text-sm text-muted wrap-anywhere">
                      <span className="font-semibold text-foreground">{copy.games.developers}:</span>{" "}
                      {game.developers.length > 0 ? game.developers.join(", ") : copy.games.noDevelopers}
                    </p>
                  </div>
                  <ButtonLink href={localizePath(locale, `/admin/games/${game.slug}`)} variant="secondary" className="shrink-0">
                    {copy.games.manage}
                  </ButtonLink>
                </Card>
              </li>
            ))}
          </ul>
        )}
      </section>

      <section aria-labelledby="admin-create">
        <Card className="flex flex-col gap-5 p-4 sm:p-6">
          <SectionHeading id="admin-create" title={copy.create.heading} intro={copy.create.intro} />
          <CreateGameForm
            copy={copy}
            languages={messages.dev.languages}
            consoles={originalPlatforms.map((id) => ({ id, name: consoleName(id) }))}
            platforms={gamePlatforms.map((id) => ({ id, name: platformName(id) }))}
            locale={locale}
          />
        </Card>
      </section>
    </AdminShell>
  );
}
