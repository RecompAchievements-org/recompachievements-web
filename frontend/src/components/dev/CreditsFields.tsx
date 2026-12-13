"use client";

import { useState } from "react";
import { Field, inputClasses } from "@/components/auth/FormParts";
import type { GameCredit } from "@/lib/api/games";
import { maxCreditName, maxCredits, maxCreditUrl } from "@/lib/creditForm";
import { cx } from "@/lib/cx";
import { secondaryButton } from "./DevParts";

export interface CreditsCopy {
  legend: string;
  hint: string;
  none: string;
  name: string;
  url: string;
  add: string;
  remove: string;
}

/** Credits for people without an account, saved with the form around it (the portal's details and
 *  the admin game form): one row per name, with an optional link, in the order shown. Removing a row
 *  takes it out of the form. `invalid` says whether the API flagged a field, such as "credits[0]".
**/
export function CreditsFields({
  id,
  initial,
  copy,
  fieldError,
  invalid,
}: {
  id: string;
  initial: GameCredit[];
  copy: CreditsCopy;
  fieldError: string;
  invalid: (field: string) => boolean;
}) {
  const [rows, setRows] = useState(() => initial.map((credit, index) => ({ key: index, ...credit })));
  const [nextKey, setNextKey] = useState(initial.length);

  return (
    <fieldset className={cx("flex flex-col gap-3 rounded-xl border p-4", invalid("credits") ? "border-danger" : "border-border")}>
      <legend className="px-1 text-sm font-semibold">{copy.legend}</legend>
      <p className="text-sm leading-relaxed text-muted">{copy.hint}</p>
      {invalid("credits") && <p className="text-sm text-danger">{fieldError}</p>}
      {rows.length === 0 && <p className="text-sm text-subtle">{copy.none}</p>}
      {rows.map((row, index) => (
        <div key={row.key} className="grid grid-cols-1 gap-3 border-t border-border pt-3 first-of-type:border-t-0 first-of-type:pt-0 sm:grid-cols-[1fr_1fr_auto] sm:items-end">
          <Field id={`${id}-${row.key}-name`} label={copy.name}>
            <input
              id={`${id}-${row.key}-name`}
              name="creditName"
              required
              maxLength={maxCreditName}
              defaultValue={row.name}
              aria-invalid={invalid(`credits[${index}]`) || undefined}
              className={inputClasses}
            />
          </Field>
          <Field id={`${id}-${row.key}-url`} label={copy.url}>
            <input
              id={`${id}-${row.key}-url`}
              name="creditUrl"
              type="url"
              inputMode="url"
              maxLength={maxCreditUrl}
              defaultValue={row.url ?? ""}
              aria-invalid={invalid(`credits[${index}]`) || undefined}
              className={inputClasses}
            />
          </Field>
          <button type="button" onClick={() => setRows((current) => current.filter((other) => other.key !== row.key))} className={cx(secondaryButton, "w-full sm:w-auto")}>
            {copy.remove}
          </button>
        </div>
      ))}
      {rows.length < maxCredits && (
        <button
          type="button"
          onClick={() => {
            setRows((current) => [...current, { key: nextKey, name: "", url: null }]);
            setNextKey((key) => key + 1);
          }}
          className={cx(secondaryButton, "w-full sm:w-auto sm:self-start")}
        >
          {copy.add}
        </button>
      )}
    </fieldset>
  );
}
