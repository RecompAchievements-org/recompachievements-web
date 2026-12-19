"use client";

import { useId, useState, type ChangeEvent } from "react";
import { uploadAchievementIconAction, type IconUploadResult } from "@/app/[lang]/dev/actions";
import { FormMessage, inputClasses } from "@/components/auth/FormParts";
import { AchievementIcon } from "@/components/game/AchievementIcon";
import { Badge } from "@/components/ui/Badge";
import type { Locale } from "@/i18n/config";
import { interpolate, plural } from "@/i18n/format";
import { iconTypes, maxIconBytes } from "@/lib/achievementIcons";
import { achievementCsvColumns, achievementsFromCsv, achievementsToCsv } from "@/lib/achievementCsv";
import { achievementKinds, rarityTiers, type AchievementKind, type RarityTier } from "@/lib/achievementVocabulary";
import type { AchievementInput, DevGame } from "@/lib/api/dev";
import type { AchievementIconUrls } from "@/lib/api/games";
import { cx } from "@/lib/cx";
import { ConfirmButton, DevMessage, hasFieldError, PendingButton, secondaryButton, useDevForm, type DevCopy } from "./DevParts";

// A CSV file larger than this isn't an achievement set.
const maxCsvBytes = 256 * 1024;
type Message = { tone: "success" | "danger"; text: string };
type Language = "en" | "es" | "pt";

/** One editable achievement. `key` keeps React's identity stable while rows move; `locked` marks a
 *  published achievement, whose API name can't change and which can't be removed.
**/
interface Row extends AchievementInput {
  key: number;
  locked: boolean;
}

let nextKey = 0;
const toRows = (achievements: AchievementInput[], published: Set<string>): Row[] =>
  achievements.map((achievement) => ({ ...achievement, key: nextKey++, locked: published.has(achievement.apiKeyName) }));

// The same shape and field order the API answers with, so saved and edited sets compare as text.
const normalize = (achievements: AchievementInput[]): AchievementInput[] =>
  achievements.map(({ apiKeyName, title, description, points, rarityTier, kind, progressionStep, iconKey }) => ({
    apiKeyName,
    title: { en: title.en, es: title.es || null, pt: title.pt || null },
    description: { en: description.en, es: description.es || null, pt: description.pt || null },
    points,
    rarityTier,
    kind,
    progressionStep: progressionStep ?? null,
    iconKey: iconKey ?? null,
  }));

const emptyAchievement = (): Row => ({
  key: nextKey++,
  locked: false,
  apiKeyName: "",
  title: { en: "" },
  description: { en: "" },
  points: 1,
  rarityTier: "common",
  kind: "standard",
  progressionStep: null,
  iconKey: null,
});

/** The set's draft, edited next to the live set. It starts from the draft when there is one, else
 *  from the live set. Published achievements keep their API name and can't be removed. While the
 *  draft is in review it's shown read-only.
**/
export function DraftEditor({
  slug,
  set,
  copy,
  rarityNames,
  dateText,
  hasVerifiedBuild,
  locale,
}: {
  slug: string;
  set: DevGame["set"];
  hasVerifiedBuild: boolean;
  copy: DevCopy;
  rarityNames: Record<RarityTier, string>;
  dateText: string | null;
  locale: Locale;
}) {
  const text = copy.set;
  const { state, pending, pendingOp, send, onSubmit } = useDevForm();
  const saved = set.draft?.achievements ?? set.live;
  const savedJson = JSON.stringify(normalize(saved));
  const published = () => new Set(set.status === "published" ? set.live.map((achievement) => achievement.apiKeyName) : []);
  const [rows, setRows] = useState(() => toRows(saved, published()));
  const [csvMessage, setCsvMessage] = useState<Message | null>(null);
  // Icon URLs by key: the saved ones, plus every icon uploaded since the page loaded.
  const [iconUrls, setIconUrls] = useState(set.icons);
  const [iconRights, setIconRights] = useState(false);
  const [iconMessage, setIconMessage] = useState<Message | null>(null);
  const [rowIconError, setRowIconError] = useState<{ row: number; text: string } | null>(null);
  const [uploadingRow, setUploadingRow] = useState<number | null>(null);
  const [bulkProgress, setBulkProgress] = useState<string | null>(null);
  const uploading = uploadingRow !== null || bulkProgress !== null;
  // The list starts closed to keep the page short; an empty set starts open, ready for its first row.
  const [listOpen, setListOpen] = useState(saved.length === 0);
  // A save the API refuses for an achievement opens the list, so the marked fields are in view.
  const [handled, setHandled] = useState(state);
  if (state !== handled) {
    setHandled(state);
    if (state.status === "error" && state.fields.some((field) => field.toLowerCase().startsWith("achievements["))) setListOpen(true);
  }
  // A save, submit, or discard changes what the server holds: start again from it.
  const [base, setBase] = useState(savedJson);
  if (base !== savedJson) {
    setBase(savedJson);
    setRows(toRows(saved, published()));
    setIconUrls((current) => ({ ...current, ...set.icons }));
    setCsvMessage(null);
  }

  const json = JSON.stringify(normalize(rows));
  const dirty = json !== savedJson;
  const hasPublished = rows.some((row) => row.locked);
  const inReview = set.draft?.status === "in_review";
  const canRequestPublication = set.status === "preview" && set.draft !== null;
  const points = rows.reduce((sum, row) => sum + (Number.isFinite(row.points) ? row.points : 0), 0);

  const update = (index: number, change: Partial<AchievementInput>) =>
    setRows((current) => current.map((row, at) => (at === index ? { ...row, ...change } : row)));
  const move = (index: number, by: number) =>
    setRows((current) => {
      const next = [...current];
      [next[index], next[index + by]] = [next[index + by], next[index]];
      return next;
    });

  const uploadIcon = async (file: File): Promise<IconUploadResult> => {
    if (file.size > maxIconBytes || !(iconTypes as readonly string[]).includes(file.type)) return { ok: false, error: "icon_invalid" };
    const form = new FormData();
    form.set("slug", slug);
    form.set("icon", file);
    form.set("rights", iconRights ? "true" : "false");
    const result = await uploadAchievementIconAction(form).catch((): IconUploadResult => ({ ok: false, error: "unavailable" }));
    if (result.ok) setIconUrls((current) => ({ ...current, [result.key]: { small: result.small, large: result.large } }));
    return result;
  };
  const setIcon = (rowKey: number, iconKey: string | null) =>
    setRows((current) => current.map((row) => (row.key === rowKey ? { ...row, iconKey } : row)));

  const uploadRowIcon = async (rowKey: number, file: File) => {
    setUploadingRow(rowKey);
    setRowIconError(null);
    setIconMessage(null);
    const result = await uploadIcon(file);
    setUploadingRow(null);
    if (result.ok) setIcon(rowKey, result.key);
    else setRowIconError({ row: rowKey, text: text.iconErrors[result.error] });
  };

  // Each file goes to the achievement whose API name matches its name without the extension.
  const uploadIcons = async (event: ChangeEvent<HTMLInputElement>) => {
    const files = [...(event.target.files ?? [])];
    event.target.value = "";
    if (files.length === 0) return;
    setRowIconError(null);
    setIconMessage(null);
    const byName = new Map(rows.filter((row) => row.apiKeyName).map((row) => [row.apiKeyName.toUpperCase(), row.key]));
    const matched = files.flatMap((file) => {
      const rowKey = byName.get(file.name.replace(/\.[^.]*$/, "").trim().toUpperCase());
      return rowKey === undefined ? [] : [{ file, rowKey }];
    });
    const unmatched = files.filter((file) => !matched.some((match) => match.file === file)).map((file) => file.name);
    const failed: string[] = [];
    for (const [index, { file, rowKey }] of matched.entries()) {
      setBulkProgress(interpolate(text.iconsUploading, { current: index + 1, total: matched.length }));
      const result = await uploadIcon(file);
      if (result.ok) setIcon(rowKey, result.key);
      else failed.push(`${file.name} (${text.iconErrors[result.error]})`);
    }
    setBulkProgress(null);
    const added = matched.length - failed.length;
    const parts = [
      added > 0 ? plural(locale, added, text.iconsAdded) : null,
      unmatched.length > 0 ? interpolate(text.iconsUnmatched, { files: unmatched.join(", ") }) : null,
      failed.length > 0 ? interpolate(text.iconsFailed, { files: failed.join("; ") }) : null,
    ].filter((part) => part !== null);
    setIconMessage({ tone: added > 0 && failed.length === 0 && unmatched.length === 0 ? "success" : "danger", text: parts.join(" ") });
  };

  const exportCsv = () => {
    const url = URL.createObjectURL(new Blob([achievementsToCsv(normalize(rows))], { type: "text/csv;charset=utf-8" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = `${slug}-achievements.csv`;
    link.click();
    URL.revokeObjectURL(url);
  };

  // The file replaces the list in the editor; nothing is saved until the developer saves the draft.
  const importCsv = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = "";
    if (!file) return;
    const result = file.size > maxCsvBytes ? ({ ok: false, error: "tooLarge" } as const) : achievementsFromCsv(await file.text());
    if (!result.ok) {
      const errors = text.csvErrors;
      setCsvMessage({
        tone: "danger",
        text:
          result.error === "invalidValue"
            ? interpolate(errors.invalidValue, { row: result.row ?? 0, column: result.column ?? "" })
            : interpolate(errors[result.error], { columns: achievementCsvColumns.join(", ") }),
      });
      return;
    }
    // A file has no icons, so each achievement keeps the icon it has in the editor.
    const icons = new Map(rows.map((row) => [row.apiKeyName, row.iconKey]));
    setRows(toRows(result.achievements.map((achievement) => ({ ...achievement, iconKey: icons.get(achievement.apiKeyName) ?? null })), published()));
    setListOpen(true);
    setCsvMessage({ tone: "success", text: plural(locale, result.achievements.length, text.csvImported) });
  };

  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-wrap items-center gap-2">
        <Badge tone={set.status === "published" ? "success" : "neutral"}>{copy.setStatus[set.status as keyof DevCopy["setStatus"]] ?? set.status}</Badge>
        {set.revision > 0 && <Badge>{interpolate(text.revision, { revision: set.revision })}</Badge>}
        {set.draft && <Badge tone={set.draft.status === "returned" ? "gold" : "accent"}>{copy.draftStatus[set.draft.status]}</Badge>}
      </div>
      {!set.draft && <p className="text-sm text-muted">{text.noDraft}</p>}
      {inReview && dateText && (
        <p className="rounded-lg border border-border bg-surface-raised p-3 text-sm">
          {interpolate(set.draft?.publicationRequested ? text.inReviewPublication : text.inReview, { date: dateText })}
        </p>
      )}
      {set.draft?.status === "returned" && set.draft.reviewNote && (
        <div className="rounded-lg border border-gold/40 bg-surface-raised p-3 text-sm">
          <p className="font-semibold text-gold">{text.returned}</p>
          <p className="mt-1 whitespace-pre-line wrap-anywhere">{set.draft.reviewNote}</p>
        </div>
      )}
      <p className="text-sm text-muted">{text.rules}</p>
      {hasPublished && <p className="text-sm text-muted">{text.publishedLocked}</p>}
      <DevMessage state={state} copy={copy} />
      {state.status === "error" && state.fields.some((field) => field.toLowerCase() === "achievements") && (
        <p className="text-sm text-danger">{text.setError}</p>
      )}

      {!inReview && (
        <div className="flex flex-col gap-3 rounded-xl border border-border bg-surface p-4">
          <p className="text-sm text-muted">{text.csvHint}</p>
          <div className="flex flex-col gap-3 sm:flex-row">
            <button type="button" onClick={exportCsv} disabled={rows.length === 0} className={cx(secondaryButton, "w-full sm:w-auto")}>
              {text.exportCsv}
            </button>
            <label className={cx(secondaryButton, "w-full cursor-pointer focus-within:outline-2 focus-within:outline-accent sm:w-auto")}>
              {text.importCsv}
              <input type="file" accept=".csv,text/csv" onChange={importCsv} className="sr-only" />
            </label>
          </div>
          <FormMessage tone={csvMessage?.tone} message={csvMessage?.text ?? null} />
        </div>
      )}

      {!inReview && (
        <div className="flex flex-col gap-3 rounded-xl border border-border bg-surface p-4">
          <p className="text-sm text-muted">{text.iconsHint}</p>
          <label className="flex items-start gap-3 text-sm text-muted">
            <input type="checkbox" checked={iconRights} onChange={(event) => setIconRights(event.target.checked)} className="mt-0.5 size-4 shrink-0 accent-accent" />
            <span>{text.iconRights}</span>
          </label>
          <label
            className={cx(
              secondaryButton,
              "w-full cursor-pointer focus-within:outline-2 focus-within:outline-accent has-disabled:cursor-not-allowed has-disabled:opacity-50 sm:w-auto sm:self-start",
            )}
          >
            {bulkProgress ?? text.uploadIcons}
            <input type="file" accept={iconTypes.join(",")} multiple disabled={!iconRights || uploading || rows.length === 0} onChange={uploadIcons} className="sr-only" />
          </label>
          <FormMessage tone={iconMessage?.tone} message={iconMessage?.text ?? null} />
        </div>
      )}

      <details open={listOpen} onToggle={(event) => setListOpen(event.currentTarget.open)} className="group/list flex flex-col">
        <summary className="flex min-h-11 cursor-pointer list-none items-center gap-3 rounded-xl border border-border bg-surface px-4 py-2 transition-colors hover:bg-surface-raised [&::-webkit-details-marker]:hidden">
          <span className="font-mono text-sm text-muted">{interpolate(text.summary, { count: rows.length, points })}</span>
          <svg viewBox="0 0 12 12" aria-hidden="true" className="ml-auto size-3 shrink-0 text-muted transition-transform group-open/list:rotate-180">
            <path d="M2.5 4.5 6 8l3.5-3.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
          </svg>
        </summary>
        <div className="flex flex-col gap-4 pt-4">
          <ol className="flex flex-col gap-4">
            {rows.map((row, index) => (
              <AchievementRow
                key={row.key}
                row={row}
                index={index}
                count={rows.length}
                locked={row.locked}
                readOnly={inReview}
                invalid={(field) => hasFieldError(state, `achievements[${index}]${field ? `.${field}` : ""}`)}
                onChange={(change) => update(index, change)}
                onMove={(by) => move(index, by)}
                onRemove={() => setRows((current) => current.filter((_, at) => at !== index))}
                icon={row.iconKey ? (iconUrls[row.iconKey] ?? null) : null}
                iconState={{
                  canUpload: iconRights && !uploading,
                  uploading: uploadingRow === row.key,
                  error: rowIconError?.row === row.key ? rowIconError.text : null,
                  rightsNeeded: !iconRights,
                }}
                onUploadIcon={(file) => uploadRowIcon(row.key, file)}
                copy={copy}
                rarityNames={rarityNames}
              />
            ))}
          </ol>
          {!inReview && (
            <button type="button" onClick={() => setRows((current) => [...current, emptyAchievement()])} className={cx(secondaryButton, "w-full sm:w-auto sm:self-start")}>
              {text.add}
            </button>
          )}
        </div>
      </details>
      {/** The draft's actions share one row on larger screens, with Discard set apart on the right. **/}
      {!inReview && (
        <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap">
          <form onSubmit={onSubmit} className="contents">
            <input type="hidden" name="op" value="save_draft" />
            <input type="hidden" name="slug" value={slug} />
            <input type="hidden" name="achievements" value={json} />
            <PendingButton label={text.save} pendingLabel={copy.saving} pending={pendingOp === "save_draft"} disabled={pending || rows.length === 0} className="w-full sm:w-auto" />
          </form>
          {set.draft && (
            <ConfirmButton
              label={text.submit}
              title={text.submitTitle}
              body={text.submitBody}
              confirmLabel={text.submit}
              cancelLabel={copy.cancel}
              fields={{ op: "submit_draft", slug }}
              action={send}
              pending={pending}
              disabled={dirty}
              danger={false}
              className="w-full sm:w-auto"
            />
          )}
          {canRequestPublication && (
            <ConfirmButton
              label={text.requestPublication}
              title={text.requestPublicationTitle}
              body={text.requestPublicationBody}
              confirmLabel={text.requestPublication}
              cancelLabel={copy.cancel}
              fields={{ op: "request_publication", slug }}
              action={send}
              pending={pending}
              disabled={dirty || !hasVerifiedBuild}
              danger={false}
              className="w-full sm:w-auto"
            />
          )}
          {set.draft && (
            <ConfirmButton
              label={text.discard}
              title={text.discardTitle}
              body={text.discardBody}
              confirmLabel={text.discard}
              cancelLabel={copy.cancel}
              fields={{ op: "discard_draft", slug }}
              action={send}
              pending={pending}
              className="w-full sm:w-auto lg:ml-auto"
            />
          )}
        </div>
      )}
      {!inReview && set.draft && dirty && <p className="text-sm text-muted">{text.saveFirst}</p>}
      {!inReview && canRequestPublication && !hasVerifiedBuild && <p className="text-sm text-muted">{text.publicationNeedsBuild}</p>}
    </div>
  );
}

function AchievementRow({
  row,
  index,
  count,
  locked,
  readOnly,
  invalid,
  onChange,
  onMove,
  onRemove,
  icon,
  iconState,
  onUploadIcon,
  copy,
  rarityNames,
}: {
  row: Row;
  index: number;
  count: number;
  locked: boolean;
  readOnly: boolean;
  invalid: (field?: string) => boolean;
  onChange: (change: Partial<AchievementInput>) => void;
  onMove: (by: number) => void;
  onRemove: () => void;
  icon: AchievementIconUrls | null;
  iconState: { canUpload: boolean; uploading: boolean; error: string | null; rightsNeeded: boolean };
  onUploadIcon: (file: File) => void;
  copy: DevCopy;
  rarityNames: Record<RarityTier, string>;
}) {
  const id = useId();
  const text = copy.set;
  const flag = (field: string) => invalid(field) || undefined;
  const label = (field: string, name: string) => (
    <label htmlFor={`${id}-${field}`} className={cx("text-sm font-semibold", invalid(field) && "text-danger")}>
      {name}
    </label>
  );
  const localized = (field: "title" | "description", language: Language, value: string) =>
    onChange({ [field]: { ...row[field], [language]: language === "en" ? value : value || null } });

  return (
    <li className={cx("flex flex-col gap-4 rounded-xl border bg-surface p-4", invalid() ? "border-danger/60" : "border-border")}>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="flex flex-wrap items-center gap-2 font-semibold">
          {interpolate(text.achievement, { number: index + 1 })}
          {locked && <Badge tone="success">{text.published}</Badge>}
        </h3>
        {!readOnly && (
          <div className="flex gap-1">
            <IconButton label={text.moveUp} disabled={index === 0} onClick={() => onMove(-1)} path="M6 9.5 10 5.5l4 4" />
            <IconButton label={text.moveDown} disabled={index === count - 1} onClick={() => onMove(1)} path="m6 7.5 4 4 4-4" />
            <IconButton label={text.remove} disabled={locked} onClick={onRemove} path="m6 6 8 8M14 6l-8 8" />
          </div>
        )}
      </div>

      <fieldset disabled={readOnly} className="grid min-w-0 grid-cols-1 gap-4 sm:grid-cols-2">
        <div className="flex flex-col gap-2 sm:col-span-2">
          <span className={cx("text-sm font-semibold", invalid("iconKey") && "text-danger")}>{text.icon}</span>
          <div className="flex items-center gap-3">
            <AchievementIcon icon={icon} rarityTier={row.rarityTier} className="size-16 text-2xl" />
            {!readOnly && (
              <div className="flex min-w-0 flex-wrap gap-2">
                <label
                  className={cx(
                    secondaryButton,
                    "cursor-pointer focus-within:outline-2 focus-within:outline-accent has-disabled:cursor-not-allowed has-disabled:opacity-50",
                  )}
                >
                  {iconState.uploading ? text.uploading : row.iconKey ? text.replaceIcon : text.uploadIcon}
                  <input
                    type="file"
                    accept={iconTypes.join(",")}
                    disabled={!iconState.canUpload}
                    onChange={(event) => {
                      const file = event.target.files?.[0];
                      event.target.value = "";
                      if (file) onUploadIcon(file);
                    }}
                    className="sr-only"
                  />
                </label>
                {row.iconKey && (
                  <button type="button" onClick={() => onChange({ iconKey: null })} disabled={iconState.uploading} className={secondaryButton}>
                    {text.removeIcon}
                  </button>
                )}
              </div>
            )}
          </div>
          {iconState.error && <p className="text-sm text-danger">{iconState.error}</p>}
          {!readOnly && <p className="text-xs text-subtle">{iconState.rightsNeeded ? text.iconRightsFirst : text.iconHint}</p>}
        </div>
        <div className="flex flex-col gap-2 sm:col-span-2">
          {label("apiKeyName", text.apiKeyName)}
          <input
            id={`${id}-apiKeyName`}
            value={row.apiKeyName}
            onChange={(event) => onChange({ apiKeyName: event.target.value.toUpperCase() })}
            readOnly={locked}
            required
            maxLength={64}
            pattern="[A-Z0-9]+(_[A-Z0-9]+)*"
            aria-invalid={flag("apiKeyName")}
            aria-describedby={`${id}-apiKeyName-hint`}
            className={cx(inputClasses, "font-mono", locked && "text-muted")}
            translate="no"
          />
          <p id={`${id}-apiKeyName-hint`} className="text-xs text-subtle">
            {text.apiKeyNameHint}
          </p>
        </div>
        <div className="flex flex-col gap-2">
          {label("title", text.title)}
          <input id={`${id}-title`} value={row.title.en} onChange={(event) => localized("title", "en", event.target.value)} required maxLength={80} aria-invalid={flag("title")} className={inputClasses} />
        </div>
        <div className="flex flex-col gap-2">
          {label("description", text.description)}
          <textarea
            id={`${id}-description`}
            value={row.description.en}
            onChange={(event) => localized("description", "en", event.target.value)}
            required
            maxLength={200}
            rows={2}
            aria-invalid={flag("description")}
            className={cx(inputClasses, "resize-y")}
          />
        </div>
        <div className="flex flex-col gap-2">
          {label("kind", text.kind)}
          <select id={`${id}-kind`} value={row.kind} onChange={(event) => onChange({ kind: event.target.value as AchievementKind })} aria-invalid={flag("kind")} className={inputClasses}>
            {achievementKinds.map((kind) => (
              <option key={kind} value={kind}>
                {text.kinds[kind]}
              </option>
            ))}
          </select>
        </div>
        <div className="flex flex-col gap-2">
          {label("rarityTier", text.rarity)}
          <select
            id={`${id}-rarityTier`}
            value={row.rarityTier}
            onChange={(event) => onChange({ rarityTier: event.target.value as RarityTier })}
            aria-invalid={flag("rarityTier")}
            className={inputClasses}
          >
            {rarityTiers.map((tier) => (
              <option key={tier} value={tier}>
                {rarityNames[tier]}
              </option>
            ))}
          </select>
        </div>
        <div className="flex flex-col gap-2">
          {label("points", text.points)}
          <input
            id={`${id}-points`}
            type="number"
            inputMode="numeric"
            min={1}
            max={10}
            required
            value={Number.isFinite(row.points) ? row.points : ""}
            onChange={(event) => onChange({ points: event.target.valueAsNumber })}
            aria-invalid={flag("points")}
            className={inputClasses}
          />
        </div>
        <div className="flex flex-col gap-2">
          {label("progressionStep", text.progressionStep)}
          <input
            id={`${id}-progressionStep`}
            type="number"
            inputMode="numeric"
            min={1}
            value={row.progressionStep ?? ""}
            onChange={(event) => onChange({ progressionStep: Number.isFinite(event.target.valueAsNumber) ? event.target.valueAsNumber : null })}
            aria-invalid={flag("progressionStep")}
            aria-describedby={`${id}-progressionStep-hint`}
            className={inputClasses}
          />
          <p id={`${id}-progressionStep-hint`} className="text-xs text-subtle">
            {text.progressionStepHint}
          </p>
        </div>

        <details className="group sm:col-span-2">
          <summary className="flex min-h-11 cursor-pointer items-center gap-2 rounded-md text-sm font-semibold text-muted hover:text-foreground">
            {text.translations}
            <svg viewBox="0 0 12 12" aria-hidden="true" className="size-3 shrink-0 group-open:rotate-180">
              <path d="M2.5 4.5 6 8l3.5-3.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
            </svg>
          </summary>
          <div className="grid grid-cols-1 gap-4 pt-2 sm:grid-cols-2">
            {(["es", "pt"] as const).map((language) => (
              <div key={language} className="flex flex-col gap-3">
                <p className="text-sm font-semibold">{copy.languages[language]}</p>
                <label className="flex flex-col gap-1 text-sm">
                  <span className="text-muted">{text.title}</span>
                  <input value={row.title[language] ?? ""} onChange={(event) => localized("title", language, event.target.value)} maxLength={80} lang={language} className={inputClasses} />
                </label>
                <label className="flex flex-col gap-1 text-sm">
                  <span className="text-muted">{text.description}</span>
                  <textarea
                    value={row.description[language] ?? ""}
                    onChange={(event) => localized("description", language, event.target.value)}
                    maxLength={200}
                    rows={2}
                    lang={language}
                    className={cx(inputClasses, "resize-y")}
                  />
                </label>
              </div>
            ))}
          </div>
        </details>
      </fieldset>
    </li>
  );
}

function IconButton({ label, disabled, onClick, path }: { label: string; disabled: boolean; onClick: () => void; path: string }) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      disabled={disabled}
      onClick={onClick}
      className="inline-flex size-11 items-center justify-center rounded-md text-muted transition-colors hover:bg-surface-raised hover:text-foreground disabled:cursor-not-allowed disabled:opacity-40"
    >
      <svg viewBox="0 0 20 20" aria-hidden="true" className="size-5">
        <path d={path} fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" />
      </svg>
    </button>
  );
}
