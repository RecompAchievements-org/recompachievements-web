"use client";

import { useId } from "react";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { platformName } from "@/components/game/names";
import type { DevGameDetails, GamePlatform } from "@/lib/api/dev";
import { cx } from "@/lib/cx";
import { CreditsFields } from "./CreditsFields";
import { DevMessage, hasFieldError, PendingButton, useDevForm, type DevCopy } from "./DevParts";

const platforms: GamePlatform[] = ["windows", "linux", "macos", "steam_deck"];

export function DetailsForm({ slug, details, copy }: { slug: string; details: DevGameDetails; copy: DevCopy }) {
  const { state, pending, onSubmit } = useDevForm();
  const id = useId();
  const text = copy.details;
  const error = (field: string) => (hasFieldError(state, field) ? copy.fieldError : null);
  const invalid = (field: string) => hasFieldError(state, field) || undefined;

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-5">
      <input type="hidden" name="op" value="details" />
      <input type="hidden" name="slug" value={slug} />
      <DevMessage state={state} copy={copy} />

      <fieldset className="flex flex-col gap-3">
        <legend className="mb-2 text-sm font-semibold">{text.summary}</legend>
        <p className={cx("text-sm", error("summary") ? "text-danger" : "text-muted")}>{error("summary") ?? text.summaryHint}</p>
        {(["en", "es", "pt"] as const).map((language) => (
          <Field key={language} id={`${id}-summary-${language}`} label={copy.languages[language]}>
            <textarea
              id={`${id}-summary-${language}`}
              name={`summary${language[0].toUpperCase()}${language[1]}`}
              defaultValue={details.summary[language] ?? ""}
              required={language === "en"}
              maxLength={300}
              rows={4}
              aria-invalid={invalid("summary")}
              className={cx(inputClasses, "resize-y")}
            />
          </Field>
        ))}
      </fieldset>

      <fieldset className="flex flex-col gap-2">
        <legend className="mb-2 text-sm font-semibold">{text.platforms}</legend>
        <div className="flex flex-wrap gap-x-5 gap-y-2">
          {platforms.map((platform) => (
            <label key={platform} className="inline-flex min-h-11 items-center gap-2">
              <input type="checkbox" name="platforms" value={platform} defaultChecked={details.platforms.includes(platform)} className="size-4 accent-accent" />
              <span translate="no">{platformName(platform)}</span>
            </label>
          ))}
        </div>
        {error("platforms") && <p className="text-sm text-danger">{error("platforms")}</p>}
      </fieldset>

      <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
        <Field id={`${id}-repo`} label={text.repoUrl} hint={text.repoUrlHint} error={error("repoUrl")}>
          <input id={`${id}-repo`} name="repoUrl" type="url" inputMode="url" maxLength={300} defaultValue={details.repoUrl ?? ""} aria-invalid={invalid("repoUrl")} className={inputClasses} />
        </Field>
        <Field id={`${id}-license`} label={text.license} hint={text.licenseHint} error={error("license")}>
          <input id={`${id}-license`} name="license" maxLength={32} defaultValue={details.license ?? ""} aria-invalid={invalid("license")} className={inputClasses} translate="no" />
        </Field>
        <Field id={`${id}-version`} label={text.latestVersion} error={error("latestVersion")}>
          <input id={`${id}-version`} name="latestVersion" maxLength={32} defaultValue={details.latestVersion ?? ""} aria-invalid={invalid("latestVersion")} className={inputClasses} />
        </Field>
        <Field id={`${id}-released`} label={text.releasedAt} error={error("releasedAt")}>
          <input id={`${id}-released`} name="releasedAt" type="date" defaultValue={details.releasedAt ?? ""} aria-invalid={invalid("releasedAt")} className={inputClasses} />
        </Field>
        <Field id={`${id}-sgdb`} label={text.steamGridDbId} hint={text.steamGridDbIdHint} error={error("steamGridDbId")}>
          <input
            id={`${id}-sgdb`}
            name="steamGridDbId"
            type="number"
            inputMode="numeric"
            min={1}
            defaultValue={details.steamGridDbId ?? ""}
            aria-invalid={invalid("steamGridDbId")}
            className={inputClasses}
          />
        </Field>
      </div>

      <CreditsFields id={`${id}-credits`} initial={details.credits} copy={text.credits} fieldError={copy.fieldError} invalid={(field) => hasFieldError(state, field)} />

      <PendingButton label={text.save} pendingLabel={copy.saving} pending={pending} className="w-full sm:w-auto sm:self-start" />
    </form>
  );
}
