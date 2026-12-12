"use client";

import { useState } from "react";
import { Badge } from "@/components/ui/Badge";
import { Tabs } from "@/components/ui/Tabs";
import { interpolate } from "@/i18n/format";
import type { DevKey } from "@/lib/api/dev";
import { ConfirmButton, DevMessage, secondaryButton, useDevForm, type DevCopy } from "./DevParts";

// Keys arrive with their dates already formatted by the page, in the visitor's language.
export type ShownKey = DevKey & { createdText: string; retiredText: string | null };

/** The game's ID (what the SDK sends as rca_config.game_id) and its keys by key ID. A new key is
 *  shown once, here, right after it's issued: it lives only in this component's state and is gone
 *  when the page is left.
**/
export function KeysPanel({ slug, gameId, keys, copy }: { slug: string; gameId: string; keys: ShownKey[]; copy: DevCopy }) {
  const { state, pending, send } = useDevForm();
  const [copied, setCopied] = useState<string | null>(null);
  const text = copy.keys;
  // Kept apart from the result line, so retiring a key right after doesn't hide the new one.
  const [issued, setIssued] = useState<{ keyId: string; key: string } | null>(null);
  const latest = state.status === "done" ? state.issuedKey : null;
  if (latest && latest !== issued) setIssued(latest);

  async function copyText(value: string) {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(value);
    } catch {
      setCopied(null);
    }
  }

  // The active keys or the retired ones, one tab each.
  function list(shown: ShownKey[], empty: string) {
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
              <p className="text-xs text-subtle">{interpolate(text.created, { date: key.createdText })}</p>
            </div>
            {!key.retiredAt && (
              <ConfirmButton
                label={text.retire}
                title={text.retireTitle}
                body={text.retireBody}
                confirmLabel={text.retire}
                cancelLabel={copy.cancel}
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
      <div className="flex flex-col gap-2">
        <p className="text-sm font-semibold">{text.gameId}</p>
        <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
          <code className="min-w-0 rounded-md bg-surface-raised p-3 font-mono text-sm break-all select-all" translate="no">
            {gameId}
          </code>
          <button type="button" onClick={() => copyText(gameId)} className={`${secondaryButton} shrink-0 sm:self-center`}>
            {copied === gameId ? text.copied : text.copy}
          </button>
        </div>
        <p className="text-xs text-subtle">{text.gameIdHint}</p>
      </div>
      {issued && (
        <div className="flex flex-col gap-3 rounded-xl border border-gold/50 bg-surface-raised p-4">
          <p className="font-semibold">{text.newKey}</p>
          <p className="text-sm text-gold">{text.newKeyWarning}</p>
          <code className="rounded-md bg-background p-3 font-mono text-sm break-all select-all" translate="no">
            {issued.key}
          </code>
          <button type="button" onClick={() => copyText(issued.key)} className={`${secondaryButton} sm:self-start`}>
            {copied === issued.key ? text.copied : text.copy}
          </button>
        </div>
      )}
      {!latest && <DevMessage state={state} copy={copy} />}

      {keys.length === 0 ? (
        <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{text.none}</p>
      ) : (
        <Tabs
          label={text.heading}
          tabs={[
            { id: "active", label: text.activeTab, content: list(keys.filter((key) => !key.retiredAt), text.noActive) },
            { id: "history", label: text.historyTab, content: list(keys.filter((key) => key.retiredAt), text.noRetired) },
          ]}
        />
      )}

      <ConfirmButton
        label={pending ? text.issuing : text.issue}
        title={text.issueTitle}
        body={text.issueBody}
        confirmLabel={text.issue}
        cancelLabel={copy.cancel}
        fields={{ op: "issue_key", slug }}
        action={send}
        pending={pending}
        danger={false}
        className="w-full sm:w-auto sm:self-start"
      />
    </div>
  );
}
