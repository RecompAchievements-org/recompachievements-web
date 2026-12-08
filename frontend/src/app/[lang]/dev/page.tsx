import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { Badge } from "@/components/ui/Badge";
import { ButtonLink } from "@/components/ui/Button";
import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { localizePath } from "@/i18n/config";
import { rich } from "@/i18n/rich";
import { getLocale, getMessages } from "@/i18n/server";
import { getDevGames } from "@/lib/api/dev";
import { getCurrentAccount, visitor } from "@/lib/auth/session";
import { siteConfig } from "@/lib/site";

export async function generateMetadata(): Promise<Metadata> {
  const { dev } = await getMessages();
  return { title: dev.metaTitle, robots: { index: false, follow: false } };
}

export default async function DevPage() {
  const { dev } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <div className="flex flex-col gap-2">
        <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{dev.title}</h1>
        <p className="leading-relaxed text-muted">{dev.intro}</p>
      </div>
      <Suspense fallback={<DevListSkeleton label={dev.loading} />}>
        <GameList />
      </Suspense>
    </div>
  );
}

async function GameList() {
  const locale = await getLocale();
  const { dev: copy } = await getMessages();
  if (!(await getCurrentAccount())) redirect(localizePath(locale, "/sign-in"));

  const result = await getDevGames(await visitor());
  if (!result.ok) return <p className="text-muted">{copy.unavailable}</p>;
  if (result.data.length === 0) {
    return (
      <p className="rounded-xl border border-dashed border-border px-5 py-8 text-center text-sm leading-relaxed text-muted">
        {rich(copy.noGames, {
          email: (
            <a href={`mailto:${siteConfig.contactEmail}`} className="text-accent underline hover:text-accent-strong">
              {siteConfig.contactEmail}
            </a>
          ),
        })}
      </p>
    );
  }

  return (
    <ul className="flex flex-col gap-3">
      {result.data.map((game) => (
        <li key={game.slug}>
          <Card className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
            <div className="flex min-w-0 flex-col gap-2">
              <p className="font-display text-lg font-semibold wrap-anywhere">{game.title}</p>
              <div className="flex flex-wrap items-center gap-2">
                <Badge tone={game.setStatus === "published" ? "success" : "neutral"}>{copy.setStatus[game.setStatus as keyof typeof copy.setStatus] ?? game.setStatus}</Badge>
                {game.draftStatus && <Badge tone={game.draftStatus === "returned" ? "gold" : "accent"}>{copy.draftStatus[game.draftStatus]}</Badge>}
                <Badge tone={game.hasActiveKey ? "success" : "neutral"}>{game.hasActiveKey ? copy.keyActive : copy.noKey}</Badge>
              </div>
            </div>
            <ButtonLink href={localizePath(locale, `/dev/games/${game.slug}`)} variant="secondary" className="shrink-0">
              {copy.manage}
            </ButtonLink>
          </Card>
        </li>
      ))}
    </ul>
  );
}

function DevListSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-3">
      {[0, 1, 2].map((index) => (
        <Card key={index} className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex flex-col gap-2">
            <SkeletonText widths={["w-48"]} className="font-display text-lg" />
            <Skeleton className="h-6 w-56 rounded-full" />
          </div>
          <Skeleton className="h-11 w-full rounded-lg sm:w-28" />
        </Card>
      ))}
    </div>
  );
}
