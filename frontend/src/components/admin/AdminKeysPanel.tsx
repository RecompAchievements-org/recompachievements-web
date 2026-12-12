"use client";

import { ConfirmButton } from "@/components/dev/DevParts";
import { Badge } from "@/components/ui/Badge";
import { Tabs } from "@/components/ui/Tabs";
import { interpolate } from "@/i18n/format";
import { AdminMessage, useAdminForm, type AdminCopy } from "./AdminParts";

// Keys arrive with their dates already formatted by the page, in the visitor's language.
export type ShownAdminKey = { keyId: string; createdText: string; createdBy: string | null; retiredText: string | null; retiredBy: string | null };

// Any game's keys by key ID, active and retired in separate tabs, with an emergency retire that records a reason.
export function AdminKeysPanel({ slug, keys, copy }: { slug: string; keys: ShownAdminKey[]; copy: AdminCopy }) {
  const { state, pending, send } = useAdminForm();
  const text = copy.keys;

  // The active keys or the retired ones, one tab each.
  function list(shown: ShownAdminKey[], empty: string) {
    if (shown.length === 0) return <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{empty}</p>;
    return (
      <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
        {shown.map((key) => (
          <li key={key.keyId} className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
            <div className="flex min-w-0 flex-col gap-1">
              <p className="flex flex-wrap items-center gap-2">
                <span className="font-mono text-sm" translate="no">
                  {interpolate(text.keyId, { keyId: key.keyId })}
                </span>
                {key.retiredText ? <Badge tone="gold">{interpolate(text.retired, { date: key.retiredText })}</Badge> : <Badge tone="success">{text.active}</Badge>}
              </p>
              <p className="text-xs text-subtle">
                {key.createdBy ? interpolate(text.createdBy, { date: key.createdText, username: key.createdBy }) : interpolate(text.created, { date: key.createdText })}
              </p>
              {key.retiredText && key.retiredBy && <p className="text-xs text-subtle">{interpolate(text.retiredBy, { username: key.retiredBy })}</p>}
            </div>
            {!key.retiredText && (
              <ConfirmButton
                label={text.retire}
                title={text.retireTitle}
                body={text.retireBody}
                confirmLabel={text.retire}
                cancelLabel={copy.cancel}
                reasonLabel={text.reason}
                fields={{ op: "retire_key", slug, keyId: key.keyId }}
                action={send}
                pending={pending}
                className="w-full shrink-0 sm:w-auto"
              />
            )}
          </li>
        ))}
      </ul>
    );
  }

  return (
    <div className="flex flex-col gap-5">
      <AdminMessage state={state} copy={copy} />
      {keys.length === 0 ? (
        <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{text.none}</p>
      ) : (
        <Tabs
          label={text.heading}
          tabs={[
            { id: "active", label: text.activeTab, content: list(keys.filter((key) => !key.retiredText), text.noActive) },
            { id: "history", label: text.historyTab, content: list(keys.filter((key) => key.retiredText), text.noRetired) },
          ]}
        />
      )}
    </div>
  );
}
