"use client";

import { useRouter } from "next/navigation";
import { useId } from "react";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { ConfirmButton } from "@/components/dev/DevParts";
import { BadgeIcon } from "@/components/profile/BadgeIcon";
import { ProfilePhoto } from "@/components/profile/ProfilePhoto";
import { Badge as Tag } from "@/components/ui/Badge";
import { localizePath, type Locale } from "@/i18n/config";
import { formatDate, interpolate } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import type { AdminBadge } from "@/lib/api/admin";
import { AdminMessage, useAdminForm, useUserSearch, type AdminCopy } from "./AdminParts";

// Finds an account by username (from two characters, after a short pause) and opens its badges.
export function BadgeUserSearch({ locale, copy }: { locale: Locale; copy: AdminCopy }) {
  const router = useRouter();
  const id = useId();
  const text = copy.badges;
  const { query, setQuery, trimmed, results, clear } = useUserSearch();

  return (
    <div className="flex flex-col gap-3">
      <Field id={`${id}-search`} label={text.search} hint={text.searchHint}>
        <input
          id={`${id}-search`}
          type="search"
          maxLength={24}
          autoComplete="off"
          autoCapitalize="none"
          autoCorrect="off"
          spellCheck={false}
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          aria-describedby={`${id}-search-hint`}
          className={inputClasses}
        />
      </Field>
      <div aria-live="polite">
        {results && results.length === 0 && <p className="text-sm text-muted">{interpolate(copy.developers.noMatches, { query: trimmed })}</p>}
        {results && results.length > 0 && (
          <ul className="flex flex-col divide-y divide-border overflow-hidden rounded-xl border border-border">
            {results.map((user) => (
              <li key={user.username}>
                <button
                  type="button"
                  onClick={() => {
                    clear();
                    router.push(`${localizePath(locale, "/admin/badges")}?user=${encodeURIComponent(user.username)}`);
                  }}
                  className="flex min-h-11 w-full items-center gap-3 p-3 text-left hover:bg-surface-raised focus-visible:bg-surface-raised"
                >
                  <ProfilePhoto avatar={user.avatar} className="size-10 rounded-md" />
                  <span className="min-w-0 flex-1 font-semibold wrap-anywhere">{user.username}</span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}

/** Every badge for one player: the ones they hold with their date, and Grant or Revoke (each with a
 *  reason) for the badges admins give. Automatic badges are only shown; the platform awards them.
**/
export function AdminBadgesPanel({
  username,
  badges,
  locale,
  copy,
  kindLabels,
  rarityLabels,
}: {
  username: string;
  badges: AdminBadge[];
  locale: Locale;
  copy: AdminCopy;
  kindLabels: Messages["profile"]["badges"]["kinds"];
  rarityLabels: Messages["rarity"];
}) {
  const { state, pending, send } = useAdminForm();
  const text = copy.badges;

  return (
    <div className="flex flex-col gap-4">
      <AdminMessage state={state} copy={copy} />
      <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
        {badges.map((badge) => (
          <li key={badge.key} className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center">
            <div className="flex min-w-0 flex-1 items-start gap-3">
              <BadgeIcon badgeKey={badge.key} kind={badge.kind} rarity={badge.rarity} className={badge.grantedAt ? "h-auto w-9" : "h-auto w-9 opacity-40"} />
              <div className="flex min-w-0 flex-col gap-1">
                <p className="font-semibold wrap-anywhere">{badge.name}</p>
                <p className="text-sm text-muted">{badge.description}</p>
                <div className="flex flex-wrap items-center gap-2">
                  <Tag tone={badge.rarity}>{rarityLabels[badge.rarity]}</Tag>
                  <span className="text-xs text-subtle">{kindLabels[badge.kind]}</span>
                  <span className="text-xs text-subtle">{badge.grantable ? text.granted : text.automatic}</span>
                </div>
                <p className="text-xs text-subtle">
                  {badge.grantedAt
                    ? interpolate(text.heldSince, { date: formatDate(locale, new Date(badge.grantedAt), { dateStyle: "medium", timeZone: "UTC" }) })
                    : text.notHeld}
                </p>
              </div>
            </div>
            {badge.grantable &&
              (badge.grantedAt ? (
                <ConfirmButton
                  label={text.revoke}
                  title={interpolate(text.revokeTitle, { badge: badge.name })}
                  body={interpolate(text.revokeBody, { badge: badge.name, username })}
                  confirmLabel={text.revoke}
                  cancelLabel={copy.cancel}
                  reasonLabel={text.reason}
                  fields={{ op: "revoke_badge", username, key: badge.key }}
                  action={send}
                  pending={pending}
                  className="w-full shrink-0 sm:w-auto"
                />
              ) : (
                <ConfirmButton
                  label={text.grant}
                  title={interpolate(text.grantTitle, { badge: badge.name })}
                  body={interpolate(text.grantBody, { badge: badge.name, username })}
                  confirmLabel={text.grant}
                  cancelLabel={copy.cancel}
                  reasonLabel={text.reason}
                  fields={{ op: "grant_badge", username, key: badge.key }}
                  action={send}
                  pending={pending}
                  danger={false}
                  className="w-full shrink-0 sm:w-auto"
                />
              ))}
          </li>
        ))}
      </ul>
    </div>
  );
}
