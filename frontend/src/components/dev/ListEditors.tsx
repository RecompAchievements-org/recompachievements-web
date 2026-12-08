"use client";

import { useId, useState } from "react";
import { inputClasses } from "@/components/auth/FormParts";
import type { DevMod, DevToggle } from "@/lib/api/dev";
import { cx } from "@/lib/cx";
import { DevMessage, hasFieldError, PendingButton, secondaryButton, useDevForm, type DevCopy } from "./DevParts";

type Keyed<T> = T & { rowKey: number };

let nextKey = 0;
const keyed = <T,>(items: T[]): Keyed<T>[] => items.map((item) => ({ ...item, rowKey: nextKey++ }));
const strip = <T,>(items: Keyed<T>[]): T[] =>
  items.map((item) => {
    const copy: Partial<Keyed<T>> = { ...item };
    delete copy.rowKey;
    return copy as T;
  });

/** Rows edited in the browser and saved as a whole list, like the API replaces them. When the saved
 *  list changes on the server, editing starts again from it.
**/
function useRows<T>(saved: T[]) {
  const savedJson = JSON.stringify(saved);
  const [rows, setRows] = useState(() => keyed(saved));
  const [base, setBase] = useState(savedJson);
  if (base !== savedJson) {
    setBase(savedJson);
    setRows(keyed(saved));
  }
  const update = (index: number, change: Partial<T>) => setRows((current) => current.map((row, at) => (at === index ? { ...row, ...change } : row)));
  const remove = (index: number) => setRows((current) => current.filter((_, at) => at !== index));
  return { rows, setRows, update, remove, json: JSON.stringify(strip(rows)) };
}

export function TogglesEditor({ slug, toggles, copy }: { slug: string; toggles: DevToggle[]; copy: DevCopy }) {
  const { state, pendingOp, pending, onSubmit } = useDevForm();
  const { rows, setRows, update, remove, json } = useRows(toggles);
  const id = useId();
  const text = copy.toggles;

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <input type="hidden" name="op" value="toggles" />
      <input type="hidden" name="slug" value={slug} />
      <input type="hidden" name="toggles" value={json} />
      <DevMessage state={state} copy={copy} />
      {rows.length === 0 && <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{text.none}</p>}
      <ul className="flex flex-col gap-3">
        {rows.map((row, index) => (
          <li key={row.rowKey} className="grid grid-cols-1 gap-3 rounded-xl border border-border p-4 sm:grid-cols-[minmax(0,1fr)_12rem_auto] sm:items-end">
            <label htmlFor={`${id}-${row.rowKey}-key`} className="flex flex-col gap-2 text-sm font-semibold">
              {text.key}
              <input
                id={`${id}-${row.rowKey}-key`}
                value={row.key}
                onChange={(event) => update(index, { key: event.target.value.toLowerCase() })}
                required
                maxLength={64}
                pattern="[a-z0-9]+(_[a-z0-9]+)*"
                aria-invalid={hasFieldError(state, `toggles[${index}].key`) || undefined}
                className={cx(inputClasses, "font-mono font-normal")}
                translate="no"
              />
            </label>
            <label htmlFor={`${id}-${row.rowKey}-class`} className="flex flex-col gap-2 text-sm font-semibold">
              {text.classification}
              <select
                id={`${id}-${row.rowKey}-class`}
                value={row.classification}
                onChange={(event) => update(index, { classification: event.target.value as DevToggle["classification"] })}
                className={cx(inputClasses, "font-normal")}
              >
                <option value="assist">{text.classifications.assist}</option>
                <option value="allowed">{text.classifications.allowed}</option>
              </select>
            </label>
            <button type="button" onClick={() => remove(index)} className={secondaryButton}>
              {text.remove}
            </button>
          </li>
        ))}
      </ul>
      <p className="text-xs text-subtle">{text.keyHint}</p>
      <div className="flex flex-col gap-3 sm:flex-row">
        <button type="button" onClick={() => setRows((current) => [...current, ...keyed<DevToggle>([{ key: "", classification: "assist" }])])} className={secondaryButton}>
          {text.add}
        </button>
        <PendingButton label={text.save} pendingLabel={copy.saving} pending={pendingOp === "toggles"} disabled={pending} />
      </div>
    </form>
  );
}

export function ModsEditor({ slug, mods, copy }: { slug: string; mods: DevMod[]; copy: DevCopy }) {
  const { state, pendingOp, pending, onSubmit } = useDevForm();
  const { rows, setRows, update, remove, json } = useRows(mods);
  const id = useId();
  const text = copy.mods;

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <input type="hidden" name="op" value="mods" />
      <input type="hidden" name="slug" value={slug} />
      <input type="hidden" name="mods" value={json} />
      <DevMessage state={state} copy={copy} />
      {rows.length === 0 && <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{text.none}</p>}
      <ul className="flex flex-col gap-3">
        {rows.map((row, index) => (
          <li key={row.rowKey} className="grid grid-cols-1 gap-3 rounded-xl border border-border p-4 sm:grid-cols-[minmax(0,1fr)_10rem_auto] sm:items-end">
            <label htmlFor={`${id}-${row.rowKey}-id`} className="flex flex-col gap-2 text-sm font-semibold">
              {text.modId}
              <input
                id={`${id}-${row.rowKey}-id`}
                value={row.modId}
                onChange={(event) => update(index, { modId: event.target.value.toLowerCase() })}
                required
                maxLength={64}
                pattern="[a-z0-9]+([\-_][a-z0-9]+)*"
                aria-invalid={hasFieldError(state, `mods[${index}].modId`) || undefined}
                className={cx(inputClasses, "font-mono font-normal")}
                translate="no"
              />
            </label>
            <label htmlFor={`${id}-${row.rowKey}-version`} className="flex flex-col gap-2 text-sm font-semibold">
              {text.version}
              <input
                id={`${id}-${row.rowKey}-version`}
                value={row.version}
                onChange={(event) => update(index, { version: event.target.value })}
                required
                maxLength={32}
                pattern="\S+"
                aria-invalid={hasFieldError(state, `mods[${index}].version`) || undefined}
                className={cx(inputClasses, "font-mono font-normal")}
                translate="no"
              />
            </label>
            <button type="button" onClick={() => remove(index)} className={secondaryButton}>
              {text.remove}
            </button>
          </li>
        ))}
      </ul>
      <div className="flex flex-col gap-3 sm:flex-row">
        <button type="button" onClick={() => setRows((current) => [...current, ...keyed<DevMod>([{ modId: "", version: "" }])])} className={secondaryButton}>
          {text.add}
        </button>
        <PendingButton label={text.save} pendingLabel={copy.saving} pending={pendingOp === "mods"} disabled={pending} />
      </div>
    </form>
  );
}
