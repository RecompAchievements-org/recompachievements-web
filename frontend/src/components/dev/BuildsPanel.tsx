"use client";

import { useId, useState } from "react";
import { Field, inputClasses } from "@/components/auth/FormParts";
import { platformName } from "@/components/game/names";
import { Badge } from "@/components/ui/Badge";
import { Tabs } from "@/components/ui/Tabs";
import { interpolate } from "@/i18n/format";
import type { DevBuild } from "@/lib/api/dev";
import { cx } from "@/lib/cx";
import { ConfirmButton, DevMessage, hasFieldError, PendingButton, secondaryButton, useDevForm, type DevCopy } from "./DevParts";

const platforms = ["windows", "linux", "macos"] as const;
const archs = ["x86_64", "arm64"] as const;

// Builds arrive with their dates already formatted by the page, in the visitor's language.
export type ShownBuild = DevBuild & { addedText: string };

// The platform and architecture selects, for a new build or a correction to one.
function PlatformFields({ id, text, platform, arch }: { id: string; text: DevCopy["builds"]; platform?: string; arch?: string }) {
  return (
    <>
      <Field id={`${id}-platform`} label={text.platform}>
        <select id={`${id}-platform`} name="platform" defaultValue={platform} className={inputClasses} translate="no">
          {platforms.map((value) => (
            <option key={value} value={value}>
              {platformName(value)}
            </option>
          ))}
        </select>
      </Field>
      <Field id={`${id}-arch`} label={text.arch}>
        <select id={`${id}-arch`} name="arch" defaultValue={arch} className={inputClasses} translate="no">
          {archs.map((value) => (
            <option key={value} value={value}>
              {value}
            </option>
          ))}
        </select>
      </Field>
    </>
  );
}

/** The game's verified builds, active and retired, and the form that registers a new one. While the
 *  set is `published`, the last active build can't be retired or deleted until a replacement is
 *  registered, so a published game always has a verified build; the API checks it again.
**/
export function BuildsPanel({ slug, builds, published, copy }: { slug: string; builds: ShownBuild[]; published: boolean; copy: DevCopy }) {
  const { state, pending, pendingOp, send, onSubmit } = useDevForm();
  const [editing, setEditing] = useState<string | null>(null);
  // Closes the edit form once a change is saved; a refused one keeps it open with what was typed.
  const [handled, setHandled] = useState(state);
  if (state !== handled) {
    setHandled(state);
    if (state.status === "done") setEditing(null);
  }
  const id = useId();
  const text = copy.builds;
  const error = (field: string) => (hasFieldError(state, field) ? copy.fieldError : null);
  const activeBuilds = builds.filter((build) => !build.retiredAt);
  const keepsLastBuild = published && activeBuilds.length === 1;

  // The builds that still verify, or the retired ones, one tab each.
  function list(shown: ShownBuild[], empty: string) {
    if (shown.length === 0) return <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{empty}</p>;
    return (
      <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
        {shown.map((build) => (
          <li key={build.id} className="flex flex-col gap-4 p-4">
            <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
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
              <div className="flex shrink-0 flex-col gap-2 sm:flex-row">
                <button
                  type="button"
                  disabled={pending}
                  aria-expanded={editing === build.id}
                  aria-controls={`${id}-edit-${build.id}`}
                  onClick={() => setEditing(editing === build.id ? null : build.id)}
                  className={secondaryButton}
                >
                  {text.edit}
                </button>
                {!build.inUse && (
                  <ConfirmButton
                    label={text.delete}
                    title={text.deleteTitle}
                    body={text.deleteBody}
                    confirmLabel={text.delete}
                    cancelLabel={copy.cancel}
                    fields={{ op: "delete_build", slug, buildId: build.id }}
                    action={send}
                    pending={pending}
                    disabled={keepsLastBuild && !build.retiredAt}
                  />
                )}
                {build.retiredAt ? (
                  <ConfirmButton
                    label={text.restore}
                    title={text.restoreTitle}
                    body={text.restoreBody}
                    confirmLabel={text.restore}
                    cancelLabel={copy.cancel}
                    fields={{ op: "restore_build", slug, buildId: build.id }}
                    action={send}
                    pending={pending}
                    danger={false}
                  />
                ) : (
                  <ConfirmButton
                    label={text.retire}
                    title={text.retireTitle}
                    body={text.retireBody}
                    confirmLabel={text.retire}
                    cancelLabel={copy.cancel}
                    fields={{ op: "retire_build", slug, buildId: build.id }}
                    action={send}
                    pending={pending}
                    disabled={keepsLastBuild}
                  />
                )}
              </div>
            </div>
            {editing === build.id && (
              <form id={`${id}-edit-${build.id}`} onSubmit={onSubmit} className="grid grid-cols-1 gap-4 rounded-xl border border-border p-4 sm:grid-cols-2">
                <input type="hidden" name="op" value="update_build" />
                <input type="hidden" name="slug" value={slug} />
                <input type="hidden" name="buildId" value={build.id} />
                <PlatformFields id={`${id}-edit`} text={text} platform={build.platform} arch={build.arch} />
                <Field id={`${id}-edit-label`} label={text.label} hint={text.labelHint} error={error("label")}>
                  <input
                    id={`${id}-edit-label`}
                    name="label"
                    required
                    maxLength={64}
                    defaultValue={build.label}
                    aria-invalid={hasFieldError(state, "label") || undefined}
                    className={inputClasses}
                  />
                </Field>
                <div className="flex items-end gap-3">
                  <PendingButton label={text.save} pendingLabel={copy.saving} pending={pendingOp === "update_build"} disabled={pending} className="flex-1 sm:flex-none" />
                  <button type="button" onClick={() => setEditing(null)} className={cx(secondaryButton, "flex-1 sm:flex-none")}>
                    {copy.cancel}
                  </button>
                </div>
                <p className="text-xs text-subtle sm:col-span-2">{text.editHint}</p>
              </form>
            )}
          </li>
        ))}
      </ul>
    );
  }

  return (
    <div className="flex flex-col gap-5">
      <DevMessage state={state} copy={copy} />
      {builds.length === 0 ? (
        <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{text.none}</p>
      ) : (
        <Tabs
          label={text.heading}
          tabs={[
            {
              id: "active",
              label: text.activeTab,
              content: (
                <div className="flex flex-col gap-3">
                  {keepsLastBuild && <p className="text-sm text-muted">{text.lastBuild}</p>}
                  {list(activeBuilds, text.noActive)}
                </div>
              ),
            },
            { id: "history", label: text.historyTab, content: list(builds.filter((build) => build.retiredAt), text.noRetired) },
          ]}
        />
      )}

      {/** Keyed by the build count, so the form empties once a build is added. **/}
      <form key={builds.length} onSubmit={onSubmit} className="grid grid-cols-1 gap-4 rounded-xl border border-border p-4 sm:grid-cols-2">
        <input type="hidden" name="op" value="add_build" />
        <input type="hidden" name="slug" value={slug} />
        <PlatformFields id={`${id}-add`} text={text} />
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
