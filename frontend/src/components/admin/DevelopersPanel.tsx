"use client";

import Link from "next/link";
import { useEffect, useId, useRef, useState } from "react";
import { searchUsersAction } from "@/app/[lang]/admin/actions";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { ConfirmButton, PendingButton, secondaryButton } from "@/components/dev/DevParts";
import { featuredPhotoClasses, ProfilePhoto } from "@/components/profile/ProfilePhoto";
import { Badge } from "@/components/ui/Badge";
import { localizePath, type Locale } from "@/i18n/config";
import { formatDate, interpolate } from "@/i18n/format";
import type { AdminUser } from "@/lib/api/admin";
import { cx } from "@/lib/cx";
import { AdminMessage, useAdminForm, type AdminCopy } from "./AdminParts";

// Developers arrive with their dates already formatted by the page, in the visitor's language.
export type ShownDeveloper = { username: string; addedText: string; addedBy: string | null };

type Search = { query: string; users: AdminUser[] };

/** Who develops the game. Admins find an account by username (from two characters, after a short
 *  pause), pick it from the matches, and check its photo, role, and join date before adding it, so
 *  the wrong account isn't added by a similar name. The API checks the account again when it's added.
**/
export function DevelopersPanel({ slug, developers, locale, copy }: { slug: string; developers: ShownDeveloper[]; locale: Locale; copy: AdminCopy }) {
  const { state, pending, pendingOp, send, onSubmit } = useAdminForm();
  const id = useId();
  const text = copy.developers;
  const [query, setQuery] = useState("");
  const [search, setSearch] = useState<Search | null>(null);
  const [selected, setSelected] = useState<AdminUser | null>(null);
  const latest = useRef("");
  const trimmed = query.trim();
  const developerNames = new Set(developers.map((developer) => developer.username.toLowerCase()));

  useEffect(() => {
    latest.current = trimmed;
    if (trimmed.length < 2) return;
    const timer = setTimeout(async () => {
      const users = await searchUsersAction(trimmed);
      if (latest.current === trimmed) setSearch({ query: trimmed, users });
    }, 250);
    return () => clearTimeout(timer);
  }, [trimmed]);

  // After a change goes through, the search empties for the next developer.
  const [handled, setHandled] = useState(state);
  if (state !== handled) {
    setHandled(state);
    if (state.status === "done") {
      setQuery("");
      setSearch(null);
      setSelected(null);
    }
  }

  const results = trimmed.length >= 2 && search?.query === trimmed ? search.users : null;
  const joined = (user: AdminUser) => interpolate(text.joined, { date: formatDate(locale, new Date(user.createdAt), { dateStyle: "medium", timeZone: "UTC" }) });

  return (
    <div className="flex flex-col gap-5">
      <AdminMessage state={state} copy={copy} />

      {developers.length === 0 ? (
        <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{text.none}</p>
      ) : (
        <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
          {developers.map((developer) => (
            <li key={developer.username} className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
              <div className="flex min-w-0 flex-col gap-1">
                <p className="font-semibold wrap-anywhere">{developer.username}</p>
                <p className="text-xs text-subtle">
                  {developer.addedBy
                    ? interpolate(text.addedBy, { date: developer.addedText, username: developer.addedBy })
                    : interpolate(text.added, { date: developer.addedText })}
                </p>
              </div>
              <ConfirmButton
                label={text.remove}
                title={text.removeTitle}
                body={interpolate(text.removeBody, { username: developer.username })}
                confirmLabel={text.remove}
                cancelLabel={copy.cancel}
                reasonLabel={text.reason}
                fields={{ op: "remove_developer", slug, username: developer.username }}
                action={send}
                pending={pending}
                className="w-full shrink-0 sm:w-auto"
              />
            </li>
          ))}
        </ul>
      )}

      {selected ? (
        <form onSubmit={onSubmit} className="flex flex-col gap-4 rounded-xl border border-accent/40 p-4">
          <input type="hidden" name="op" value="add_developer" />
          <input type="hidden" name="slug" value={slug} />
          <input type="hidden" name="username" value={selected.username} />
          <p className="text-sm font-semibold">{text.confirmHeading}</p>
          <div className="flex flex-col gap-4 sm:flex-row">
            <ProfilePhoto
              avatar={selected.avatar}
              variant="large"
              label={interpolate(text.photoOf, { username: selected.username })}
              className={cx(featuredPhotoClasses, "self-center sm:self-start")}
            />
            <div className="flex min-w-0 flex-1 flex-col gap-2">
              <div className="flex flex-wrap items-center gap-2">
                <p className="font-display text-xl font-semibold wrap-anywhere">{selected.username}</p>
                <Badge tone={selected.role === "player" ? "neutral" : "accent"}>{text.roles[selected.role]}</Badge>
              </div>
              <p className="text-sm text-muted">{joined(selected)}</p>
              <Link
                href={localizePath(locale, `/account/${selected.username}`)}
                target="_blank"
                className="inline-flex min-h-11 items-center self-start text-sm text-accent underline hover:text-accent-strong"
              >
                {text.viewProfile}
              </Link>
              <p className="text-sm text-muted">{text.confirmHint}</p>
            </div>
          </div>
          <div className="flex flex-col gap-3 sm:flex-row sm:justify-end">
            <button type="button" onClick={() => setSelected(null)} disabled={pending} className={cx(secondaryButton, "w-full sm:w-auto")}>
              {text.pickAnother}
            </button>
            <PendingButton label={text.add} pendingLabel={text.adding} pending={pendingOp === "add_developer"} disabled={pending} className="w-full sm:w-auto" />
          </div>
        </form>
      ) : (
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
            {results && results.length === 0 && <p className="text-sm text-muted">{interpolate(text.noMatches, { query: trimmed })}</p>}
            {results && results.length > 0 && (
              <ul className="flex flex-col divide-y divide-border overflow-hidden rounded-xl border border-border">
                {results.map((user) => {
                  const isDeveloper = developerNames.has(user.username.toLowerCase());
                  return (
                    <li key={user.username}>
                      <button
                        type="button"
                        onClick={() => setSelected(user)}
                        disabled={isDeveloper}
                        className="flex min-h-11 w-full items-center gap-3 p-3 text-left hover:bg-surface-raised focus-visible:bg-surface-raised disabled:cursor-not-allowed disabled:opacity-60 disabled:hover:bg-transparent"
                      >
                        <ProfilePhoto avatar={user.avatar} className="size-10 rounded-md" />
                        <span className="flex min-w-0 flex-1 flex-col">
                          <span className="font-semibold wrap-anywhere">{user.username}</span>
                          <span className="text-xs text-subtle">{isDeveloper ? text.alreadyDeveloper : joined(user)}</span>
                        </span>
                        {user.role !== "player" && <Badge tone="accent">{text.roles[user.role]}</Badge>}
                      </button>
                    </li>
                  );
                })}
              </ul>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
