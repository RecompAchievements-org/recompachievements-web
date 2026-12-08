"use client";

import { useId } from "react";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { platformName } from "@/components/game/names";
import { Badge } from "@/components/ui/Badge";
import { interpolate } from "@/i18n/format";
import type { DevBuild } from "@/lib/api/dev";
import { cx } from "@/lib/cx";
import { ConfirmButton, DevMessage, hasFieldError, PendingButton, useDevForm, type DevCopy } from "./DevParts";

const platforms = ["windows", "linux", "macos"] as const;
const archs = ["x86_64", "arm64"] as const;

// Builds arrive with their dates already formatted by the page, in the visitor's language.
export type ShownBuild = DevBuild & { addedText: string };

export function BuildsPanel({ slug, builds, copy }: { slug: string; builds: ShownBuild[]; copy: DevCopy }) {
  const { state, pending, pendingOp, send, onSubmit } = useDevForm();
  const id = useId();
  const text = copy.builds;
  const error = (field: string) => (hasFieldError(state, field) ? copy.fieldError : null);

  return (
    <div className="flex flex-col gap-5">
      <DevMessage state={state} copy={copy} />
      {builds.length === 0 ? (
        <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{text.none}</p>
      ) : (
        <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
          {builds.map((build) => (
            <li key={build.id} className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
              <div className="flex min-w-0 flex-col gap-1">
                <p className="flex flex-wrap items-center gap-2 font-semibold">
                  <span className="wrap-anywhere">{build.label}</span>
                  <Badge>
                    <span translate="no">
                      {platformName(build.platform)} · {build.arch}
                    </span>
                  </Badge>
                  {build.retiredAt && <Badge tone="gold">{text.retired}</Badge>}
                </p>
                <p className={cx("font-mono text-xs break-all", build.retiredAt ? "text-subtle" : "text-muted")} translate="no">
                  {build.sha256}
                </p>
                <p className="text-xs text-subtle">{interpolate(text.added, { date: build.addedText })}</p>
              </div>
              {!build.retiredAt && (
                <ConfirmButton
                  label={text.retire}
                  title={text.retireTitle}
                  body={text.retireBody}
                  confirmLabel={text.retire}
                  cancelLabel={copy.cancel}
                  fields={{ op: "retire_build", slug, buildId: build.id }}
                  action={send}
                  pending={pending}
                  className="w-full shrink-0 sm:w-auto"
                />
              )}
            </li>
          ))}
        </ul>
      )}

      {/** Keyed by the build count, so the form empties once a build is added. **/}
      <form key={builds.length} onSubmit={onSubmit} className="grid grid-cols-1 gap-4 rounded-xl border border-border p-4 sm:grid-cols-2">
        <input type="hidden" name="op" value="add_build" />
        <input type="hidden" name="slug" value={slug} />
        <Field id={`${id}-platform`} label={text.platform}>
          <select id={`${id}-platform`} name="platform" className={inputClasses} translate="no">
            {platforms.map((platform) => (
              <option key={platform} value={platform}>
                {platformName(platform)}
              </option>
            ))}
          </select>
        </Field>
        <Field id={`${id}-arch`} label={text.arch}>
          <select id={`${id}-arch`} name="arch" className={inputClasses} translate="no">
            {archs.map((arch) => (
              <option key={arch} value={arch}>
                {arch}
              </option>
            ))}
          </select>
        </Field>
        <div className="sm:col-span-2">
          <Field id={`${id}-sha256`} label={text.sha256} hint={text.sha256Hint} error={error("sha256")}>
            <input
              id={`${id}-sha256`}
              name="sha256"
              required
              pattern="[0-9a-fA-F]{64}"
              maxLength={64}
              spellCheck={false}
              autoComplete="off"
              aria-invalid={hasFieldError(state, "sha256") || undefined}
              className={cx(inputClasses, "font-mono text-sm")}
              translate="no"
            />
          </Field>
        </div>
        <Field id={`${id}-label`} label={text.label} hint={text.labelHint} error={error("label")}>
          <input id={`${id}-label`} name="label" required maxLength={64} aria-invalid={hasFieldError(state, "label") || undefined} className={inputClasses} />
        </Field>
        <div className="flex items-end">
          <PendingButton label={text.add} pendingLabel={copy.saving} pending={pendingOp === "add_build"} disabled={pending} className="w-full sm:w-auto" />
        </div>
      </form>
    </div>
  );
}
