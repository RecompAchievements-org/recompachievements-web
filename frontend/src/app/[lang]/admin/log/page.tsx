import type { Metadata } from "next";
import { Suspense } from "react";
import { AdminLogList, AdminShell, AdminSkeleton } from "@/components/admin/AdminShell";
import { ButtonLink } from "@/components/ui/Button";
import { localizePath } from "@/i18n/config";
import { getLocale, getMessages } from "@/i18n/server";
import { getAdminLog } from "@/lib/api/admin";
import { visitor } from "@/lib/auth/session";
import { requireAdmin } from "@/lib/auth/staff";

export async function generateMetadata(): Promise<Metadata> {
  const { admin } = await getMessages();
  return { title: admin.log.heading, robots: { index: false, follow: false } };
}

export default async function AdminLogPage({ searchParams }: PageProps<"/[lang]/admin/log">) {
  const { admin } = await getMessages();
  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-6 px-4 py-12 sm:px-6 sm:py-16">
      <div className="flex flex-col gap-2">
        <h1 className="font-display text-3xl font-bold tracking-tight sm:text-4xl">{admin.log.heading}</h1>
        <p className="leading-relaxed text-muted">{admin.log.intro}</p>
      </div>
      <Suspense fallback={<AdminSkeleton label={admin.loading} />}>
        <Log searchParams={searchParams} />
      </Suspense>
    </div>
  );
}

async function Log({ searchParams }: Pick<PageProps<"/[lang]/admin/log">, "searchParams">) {
  await requireAdmin();
  const locale = await getLocale();
  const { admin: copy } = await getMessages();
  const { before } = await searchParams;
  const result = await getAdminLog(typeof before === "string" ? before : null, await visitor());

  return (
    <AdminShell locale={locale} copy={copy} active="log">
      {result.ok ? <AdminLogList entries={result.data.actions} locale={locale} copy={copy} /> : <p className="text-muted">{copy.unavailable}</p>}
      {result.ok && result.data.nextCursor && (
        <ButtonLink href={`${localizePath(locale, "/admin/log")}?before=${encodeURIComponent(result.data.nextCursor)}`} variant="secondary" className="self-center">
          {copy.log.older}
        </ButtonLink>
      )}
    </AdminShell>
  );
}
