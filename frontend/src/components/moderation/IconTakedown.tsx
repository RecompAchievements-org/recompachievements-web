"use client";

import { useActionState, useId } from "react";
import { moderationAction, type ModerationState } from "@/app/[lang]/moderation/actions";
import { FormMessage, inputClasses, SubmitButton } from "@/components/auth/FormParts";
import { AchievementIcon } from "@/components/game/AchievementIcon";
import { newTabProps } from "@/components/ui/newTab";
import type { Messages } from "@/i18n/server";
import type { AchievementIconUrls, RarityTier } from "@/lib/api/games";
import { cx } from "@/lib/cx";

export interface LiveIcon {
  apiKeyName: string;
  title: string;
  rarityTier: RarityTier;
  icon: AchievementIconUrls;
}

/** The live achievements that have an icon, each with a takedown form that needs a reason. A
 *  takedown puts the placeholder back on every achievement of the game using that image, blocks the
 *  image for good, and emails the developers; the API checks the staff member again. The result
 *  lives here because a finished takedown removes its own row.
**/
export function IconTakedown({
  slug,
  icons,
  labels,
  reasonLabel,
  workingLabel,
  newTabHint,
  errors,
}: {
  slug: string;
  icons: LiveIcon[];
  labels: Messages["moderation"]["sets"]["icons"];
  reasonLabel: string;
  workingLabel: string;
  newTabHint: string;
  errors: Messages["auth"]["errors"];
}) {
  const [state, action] = useActionState(moderationAction, { status: "idle" } satisfies ModerationState);

  return (
    <div className="flex flex-col gap-3">
      {state.status === "error" && <FormMessage message={errors[state.error]} />}
      {state.status === "done" && <FormMessage tone={state.cachePurged ? "success" : "danger"} message={state.cachePurged ? labels.done : labels.cacheWarning} />}
      {icons.length === 0 ? (
        <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{labels.none}</p>
      ) : (
        <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
          {icons.map((item) => (
            <IconRow
              key={item.apiKeyName}
              slug={slug}
              item={item}
              labels={labels}
              reasonLabel={reasonLabel}
              workingLabel={workingLabel}
              newTabHint={newTabHint}
              action={action}
            />
          ))}
        </ul>
      )}
    </div>
  );
}

function IconRow({
  slug,
  item,
  labels,
  reasonLabel,
  workingLabel,
  newTabHint,
  action,
}: {
  slug: string;
  item: LiveIcon;
  labels: Messages["moderation"]["sets"]["icons"];
  reasonLabel: string;
  workingLabel: string;
  newTabHint: string;
  action: (formData: FormData) => void;
}) {
  const id = useId();
  return (
    <li className="flex flex-col gap-3 p-4">
      <div className="flex items-center gap-3">
        <AchievementIcon icon={item.icon} rarityTier={item.rarityTier} className="size-16 text-2xl" />
        <div className="flex min-w-0 flex-col gap-0.5">
          <p className="font-semibold wrap-anywhere">{item.title}</p>
          <p className="font-mono text-xs text-subtle wrap-anywhere" translate="no">
            {item.apiKeyName}
          </p>
          <a href={item.icon.large} {...newTabProps} className="self-start text-sm text-accent underline hover:text-accent-strong">
            {labels.openLarge}
            <span className="sr-only"> {newTabHint}</span>
          </a>
        </div>
      </div>
      <details className="group">
        <summary className="flex min-h-11 cursor-pointer items-center justify-between gap-3 rounded-md px-2 font-semibold text-danger hover:bg-surface-raised">
          {labels.remove}
          <svg viewBox="0 0 12 12" aria-hidden="true" className="size-3 shrink-0 text-muted group-open:rotate-180">
            <path d="M2.5 4.5 6 8l3.5-3.5" fill="none" stroke="currentColor" strokeWidth="1.5" />
          </svg>
        </summary>
        <form action={action} className="flex flex-col gap-3 px-2 pt-2 pb-2">
          <p className="text-sm text-muted">{labels.removeBody}</p>
          <input type="hidden" name="op" value="remove_achievement_icon" />
          <input type="hidden" name="slug" value={slug} />
          <input type="hidden" name="apiKeyName" value={item.apiKeyName} />
          <div className="flex flex-col gap-2">
            <label htmlFor={`${id}-reason`} className="text-sm font-semibold">
              {reasonLabel}
            </label>
            <textarea id={`${id}-reason`} name="reason" required maxLength={500} rows={2} className={cx(inputClasses, "resize-none")} />
            <p className="text-xs text-subtle">{labels.reasonShared}</p>
          </div>
          <SubmitButton variant="secondary" label={labels.remove} pendingLabel={workingLabel} className="w-full sm:w-auto sm:self-start" />
        </form>
      </details>
    </li>
  );
}
