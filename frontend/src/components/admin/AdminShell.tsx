import Link from "next/link";
import type { ReactNode } from "react";
import type { AdminCopy } from "@/components/admin/AdminParts";
import { Card } from "@/components/ui/Card";
import { Skeleton, SkeletonText } from "@/components/ui/Skeleton";
import { localizePath, type Locale } from "@/i18n/config";
import { formatDate } from "@/i18n/format";
import type { AdminAction } from "@/lib/api/admin";
import { cx } from "@/lib/cx";

export const adminDate = (locale: Locale, value: string) => formatDate(locale, new Date(value), { dateStyle: "medium", timeZone: "UTC" });
const adminDateTime = (locale: Locale, value: string) => formatDate(locale, new Date(value), { dateStyle: "medium", timeStyle: "short", timeZone: "UTC" });

// The admin area's sections, with the current one marked.
export function AdminShell({ locale, copy, active, children }: { locale: Locale; copy: AdminCopy; active: "games" | "badges" | "log"; children: ReactNode }) {
  const links = [
    { key: "games", href: "/admin", label: copy.nav.games },
    { key: "badges", href: "/admin/badges", label: copy.nav.badges },
    { key: "log", href: "/admin/log", label: copy.nav.log },
  ] as const;
  return (
    <div className="flex flex-col gap-6">
      <nav aria-label={copy.nav.label} className="flex flex-wrap gap-2">
        {links.map((link) => (
          <Link
            key={link.key}
            href={localizePath(locale, link.href)}
            aria-current={link.key === active ? "page" : undefined}
            className={cx(
              "inline-flex min-h-11 items-center rounded-lg border px-4 text-sm font-semibold transition-colors",
              link.key === active ? "border-accent text-foreground" : "border-border text-muted hover:border-border-strong",
            )}
          >
            {link.label}
          </Link>
        ))}
      </nav>
      {children}
    </div>
  );
}

// Admin log entries: who did what to which game or account, and why.
export function AdminLogList({ entries, locale, copy }: { entries: AdminAction[]; locale: Locale; copy: AdminCopy }) {
  const text = copy.log;
  if (entries.length === 0) return <p className="rounded-xl border border-dashed border-border px-5 py-8 text-center text-sm text-muted">{text.empty}</p>;

  return (
    <ul className="flex flex-col gap-3">
      {entries.map((entry) => (
        <li key={entry.id}>
          <Card className="flex flex-col gap-2 p-4">
            <p className="text-sm text-subtle">{adminDateTime(locale, entry.createdAt)}</p>
            <p className="text-sm text-muted wrap-anywhere">
              <span className="font-semibold text-foreground">{entry.adminUsername ?? text.unknownAdmin}</span>{" "}
              {text.actions[entry.action as keyof typeof text.actions] ?? entry.action}
              {entry.gameSlug && (
                <>
                  {": "}
                  <Link href={localizePath(locale, `/admin/games/${entry.gameSlug}`)} className="text-accent underline hover:text-accent-strong" translate="no">
                    {entry.gameSlug}
                  </Link>
                </>
              )}
              {entry.targetUsername && <> → {entry.targetUsername}</>}
              {entry.detail && (
                <>
                  {" "}
                  <span className="font-mono" translate="no">
                    ({entry.detail})
                  </span>
                </>
              )}
            </p>
            {entry.reason && (
              <p className="text-sm leading-relaxed wrap-anywhere whitespace-pre-line">
                <span className="font-semibold">{text.reason}:</span> {entry.reason}
              </p>
            )}
          </Card>
        </li>
      ))}
    </ul>
  );
}

export function AdminSkeleton({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-6">
      <div className="flex gap-2">
        <Skeleton className="h-11 w-24 rounded-lg" />
        <Skeleton className="h-11 w-36 rounded-lg" />
      </div>
      {[0, 1, 2].map((index) => (
        <Card key={index} className="flex flex-col gap-3 p-4">
          <SkeletonText widths={["w-48"]} className="font-display text-lg" />
          <Skeleton className="h-6 w-56 rounded-full" />
        </Card>
      ))}
    </div>
  );
}
