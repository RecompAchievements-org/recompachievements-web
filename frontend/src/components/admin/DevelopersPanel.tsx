"use client";

import { useEffect, useId, useRef, useState } from "react";
import { searchUsersAction } from "@/app/[lang]/admin/actions";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { ConfirmButton, PendingButton } from "@/components/dev/DevParts";
import { interpolate } from "@/i18n/format";
import { AdminMessage, useAdminForm, type AdminCopy } from "./AdminParts";

// Developers arrive with their dates already formatted by the page, in the visitor's language.
export type ShownDeveloper = { username: string; addedText: string; addedBy: string | null };

/** Who develops the game. The username field suggests accounts as the admin types (from two
 *  characters, after a short pause); the API checks the account again when it's added.
**/
export function DevelopersPanel({ slug, developers, copy }: { slug: string; developers: ShownDeveloper[]; copy: AdminCopy }) {
  const { state, pending, pendingOp, send, onSubmit } = useAdminForm();
  const id = useId();
  const text = copy.developers;
  const [query, setQuery] = useState("");
  const [suggestions, setSuggestions] = useState<string[]>([]);
  const latest = useRef("");

  useEffect(() => {
    latest.current = query;
    if (query.trim().length < 2) return;
    const timer = setTimeout(async () => {
      const found = await searchUsersAction(query);
      if (latest.current === query) setSuggestions(found);
    }, 250);
    return () => clearTimeout(timer);
  }, [query]);

  // After a change goes through, the field empties for the next developer.
  const [handled, setHandled] = useState(state);
  if (state !== handled) {
    setHandled(state);
    if (state.status === "done") {
      setQuery("");
      setSuggestions([]);
    }
  }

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

      <form onSubmit={onSubmit} className="flex flex-col gap-3 sm:flex-row sm:items-start">
        <input type="hidden" name="op" value="add_developer" />
        <input type="hidden" name="slug" value={slug} />
        <div className="flex-1">
          <Field id={`${id}-username`} label={text.username} hint={text.usernameHint}>
            <input
              id={`${id}-username`}
              name="username"
              required
              minLength={3}
              maxLength={24}
              pattern="[A-Za-z0-9_\-]+"
              list={`${id}-suggestions`}
              autoComplete="off"
              autoCapitalize="none"
              autoCorrect="off"
              spellCheck={false}
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              className={inputClasses}
            />
          </Field>
          <datalist id={`${id}-suggestions`}>
            {(query.trim().length >= 2 ? suggestions : []).map((username) => (
              <option key={username} value={username} />
            ))}
          </datalist>
        </div>
        <PendingButton
          label={text.add}
          pendingLabel={text.adding}
          pending={pendingOp === "add_developer"}
          disabled={pending}
          variant="secondary"
          className="w-full sm:mt-7 sm:w-auto"
        />
      </form>
    </div>
  );
}
