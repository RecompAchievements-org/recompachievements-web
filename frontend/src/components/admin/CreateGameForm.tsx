"use client";

import { useId } from "react";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { hasFieldError, PendingButton } from "@/components/dev/DevParts";
import type { Locale } from "@/i18n/config";
import { cx } from "@/lib/cx";
import { AdminMessage, useAdminForm, type AdminCopy } from "./AdminParts";

export type Choice = { id: string; name: string };

// A new game; on success the action opens its admin page.
export function CreateGameForm({
  copy,
  languages,
  consoles,
  platforms,
  locale,
}: {
  copy: AdminCopy;
  languages: Record<"en" | "es" | "pt", string>;
  consoles: Choice[];
  platforms: Choice[];
  locale: Locale;
}) {
  const { state, pending, onSubmit } = useAdminForm();
  const id = useId();
  const text = copy.create;
  const error = (field: string) => (hasFieldError(state, field) ? copy.fieldError : null);
  const invalid = (field: string) => hasFieldError(state, field) || undefined;

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-5">
      <input type="hidden" name="op" value="create_game" />
      <input type="hidden" name="locale" value={locale} />
      <AdminMessage state={state} copy={copy} />

      <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
        <Field id={`${id}-slug`} label={text.slug} hint={text.slugHint} error={error("slug")}>
          <input
            id={`${id}-slug`}
            name="slug"
            required
            minLength={3}
            maxLength={64}
            pattern="[a-z0-9]+(-[a-z0-9]+)*"
            autoCapitalize="none"
            autoCorrect="off"
            spellCheck={false}
            aria-invalid={invalid("slug")}
            className={cx(inputClasses, "font-mono")}
            translate="no"
          />
        </Field>
        <Field id={`${id}-title`} label={text.title} error={error("title")}>
          <input id={`${id}-title`} name="title" required maxLength={120} aria-invalid={invalid("title")} className={inputClasses} />
        </Field>
        <Field id={`${id}-console`} label={text.originalPlatform} error={error("originalPlatform")}>
          <select id={`${id}-console`} name="originalPlatform" required aria-invalid={invalid("originalPlatform")} className={inputClasses} translate="no">
            {consoles.map((console) => (
              <option key={console.id} value={console.id}>
                {console.name}
              </option>
            ))}
          </select>
        </Field>
        <Field id={`${id}-original`} label={text.originalGame} error={error("originalGame")}>
          <input id={`${id}-original`} name="originalGame" required maxLength={120} aria-invalid={invalid("originalGame")} className={inputClasses} />
        </Field>
      </div>

      <fieldset className="flex flex-col gap-2">
        <legend className="mb-2 text-sm font-semibold">{text.platforms}</legend>
        <div className="flex flex-wrap gap-x-5 gap-y-2">
          {platforms.map((platform) => (
            <label key={platform.id} className="inline-flex min-h-11 items-center gap-2">
              <input type="checkbox" name="platforms" value={platform.id} className="size-4 accent-accent" />
              <span translate="no">{platform.name}</span>
            </label>
          ))}
        </div>
        {error("platforms") && <p className="text-sm text-danger">{error("platforms")}</p>}
      </fieldset>

      <fieldset className="flex flex-col gap-3">
        <legend className="mb-2 text-sm font-semibold">{text.summary}</legend>
        <p className={cx("text-sm", error("summary") ? "text-danger" : "text-muted")}>{error("summary") ?? text.summaryHint}</p>
        {(["en", "es", "pt"] as const).map((language) => (
          <Field key={language} id={`${id}-summary-${language}`} label={languages[language]}>
            <textarea
              id={`${id}-summary-${language}`}
              name={`summary${language[0].toUpperCase()}${language[1]}`}
              required={language === "en"}
              maxLength={300}
              rows={3}
              aria-invalid={invalid("summary")}
              className={cx(inputClasses, "resize-y")}
            />
          </Field>
        ))}
      </fieldset>

      <PendingButton label={text.submit} pendingLabel={text.submitting} pending={pending} className="w-full sm:w-auto sm:self-start" />
    </form>
  );
}
