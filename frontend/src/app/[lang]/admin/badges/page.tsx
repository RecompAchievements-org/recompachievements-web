import type { Metadata } from "next";
import { Suspense } from "react";
import { AdminShell, AdminSkeleton } from "@/components/admin/AdminShell";
import { AdminBadgesPanel, BadgeUserSearch } from "@/components/admin/BadgesPanel";
import { Card } from "@/components/ui/Card";
import { getLocale, getMessages } from "@/i18n/server";
import { getAdminUserBadges } from "@/lib/api/admin";
import { usernamePattern } from "@/lib/auth/forms";
import { visitor } from "@/lib/auth/session";
import { requireAdmin } from "@/lib/auth/staff";

export async function generateMetadata(): Promise<Metadata> {
  const { admin } = await getMessages();
  return { title: admin.badges.heading, robots: { index: false, follow: false } };
}

export default async function AdminBadgesPage({ searchParams }: PageProps<"/[lang]/admin/badges">) {
  const { admin } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <div className="flex flex-col gap-2">
        <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{admin.badges.heading}</h1>
        <p className="leading-relaxed text-muted">{admin.badges.intro}</p>
      </div>
      <Suspense fallback={<AdminSkeleton label={admin.loading} />}>
        <Badges searchParams={searchParams} />
      </Suspense>
    </div>
  );
}

// ?user= picks the account; the search fills it in.
async function Badges({ searchParams }: Pick<PageProps<"/[lang]/admin/badges">, "searchParams">) {
  await requireAdmin();
  const locale = await getLocale();
  const { admin: copy, profile, rarity } = await getMessages();
  const { user } = await searchParams;
  const username = typeof user === "string" && usernamePattern.test(user) ? user : null;
  const result = username ? await getAdminUserBadges(username, locale, await visitor()) : null;

  return (
    <AdminShell locale={locale} copy={copy} active="badges">
      <Card className="flex flex-col gap-4 p-5 sm:p-6">
        <BadgeUserSearch locale={locale} copy={copy} />
      </Card>
      {result && !result.ok && (
        <p className="text-muted">{result.status === 404 ? copy.badges.notFound : copy.unavailable}</p>
      )}
      {result?.ok && (
        <Card className="flex flex-col gap-4 p-5 sm:p-6">
          <h2 className="font-display text-xl font-semibold wrap-anywhere">{result.data.username}</h2>
          <AdminBadgesPanel
            username={result.data.username}
            badges={result.data.badges}
            locale={locale}
            copy={copy}
            kindLabels={profile.badges.kinds}
            rarityLabels={rarity}
          />
        </Card>
      )}
    </AdminShell>
  );
}
