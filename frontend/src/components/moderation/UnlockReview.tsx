"use client";

import { useActionState, useId, type ReactNode } from "react";
import { moderationAction, type ModerationState } from "@/app/[lang]/moderation/actions";
import { FormMessage, inputClasses, SubmitButton } from "@/components/auth/FormParts";
import { ConfirmButton } from "@/components/dev/DevParts";
import { AchievementIcon } from "@/components/game/AchievementIcon";
import { Badge } from "@/components/ui/Badge";
import { Tabs } from "@/components/ui/Tabs";
import { interpolate } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import type { ModerationGameDetail, ModerationSession, ModerationUnlock, UnlockRemoval } from "@/lib/api/moderation";
import { cx } from "@/lib/cx";
import type { MedalTier } from "@/lib/medals";

type Labels = Messages["moderation"]["unlocks"];

// Dates arrive already formatted by the page, in the visitor's language.
export type ShownUnlock = ModerationUnlock & { earnedText: string; hardcoreText: string | null; sessionNumber: number | null };
export type ShownSession = ModerationSession & { number: number; startedText: string; endedText: string | null; downgradedText: string | null };
export type ShownRemoval = UnlockRemoval & { removedText: string; originalText: string; restoredText: string | null };
export type ShownGameDetail = Omit<ModerationGameDetail, "unlocks" | "sessions" | "removals" | "block" | "medal"> & {
  block: { moderatorUsername: string | null; reason: string; createdText: string } | null;
  // The current medal and when its tier was reached.
  medal: { tier: MedalTier; reachedText: string | null } | null;
  unlocks: ShownUnlock[];
  sessions: ShownSession[];
  removals: ShownRemoval[];
};

/** A player's unlocks in one game for staff: each with the session behind it, the tools to remove
 *  them or make them softcore (and block the game), and the removal history with Restore. The API
 *  checks every action again.
**/
export function UnlockReview({
  detail,
  reportId,
  canAct,
  labels,
  reasonLabel,
  reasonShared,
  doneLabel,
  cancelLabel,
  deletedAccount,
  tierNames,
  errors,
}: {
  detail: ShownGameDetail;
  reportId: string | null;
  canAct: boolean;
  labels: Labels;
  reasonLabel: string;
  reasonShared: string;
  doneLabel: string;
  cancelLabel: string;
  deletedAccount: string;
  tierNames: Record<MedalTier, string>;
  errors: Messages["auth"]["errors"];
}) {
  const [state, action, pending] = useActionState(moderationAction, { status: "idle" } satisfies ModerationState);
  const target = { username: detail.username, slug: detail.slug, ...(reportId ? { reportId } : {}) };
  const confirm = (op: string, label: string, title: string, body: string, extra: Record<string, string> = {}, danger = true) => (
    <ConfirmButton
      label={label}
      title={title}
      body={body}
      confirmLabel={label}
      cancelLabel={cancelLabel}
      reasonLabel={reasonLabel}
      fields={{ op, ...target, ...extra }}
      action={action}
      pending={pending}
      danger={danger}
      className="w-full shrink-0 sm:w-auto"
    />
  );

  return (
    <div className="flex flex-col gap-5">
      {state.status === "error" && <FormMessage message={errors[state.error]} />}
      {state.status === "done" && (
        <FormMessage
          tone="success"
          message={
            state.medal
              ? `${doneLabel} ${interpolate(labels.medalChanged, {
                  from: state.medal.from ? tierNames[state.medal.from] : labels.noMedal,
                  to: state.medal.to ? tierNames[state.medal.to] : labels.noMedal,
                })}`
              : doneLabel
          }
        />
      )}

      <p className="text-sm text-muted">
        {detail.medal
          ? interpolate(detail.medal.reachedText ? labels.medalSince : labels.medalHeld, { medal: tierNames[detail.medal.tier], date: detail.medal.reachedText ?? "" })
          : labels.noMedalYet}
      </p>

      <div className="flex flex-col gap-3 rounded-xl border border-border p-4 sm:flex-row sm:items-center sm:justify-between">
        <p className={cx("text-sm wrap-anywhere", detail.block ? "text-gold" : "text-muted")}>
          {detail.block
            ? interpolate(labels.blockedSince, {
                date: detail.block.createdText,
                moderator: detail.block.moderatorUsername ?? deletedAccount,
                reason: detail.block.reason,
              })
            : labels.blockBody}
        </p>
        {canAct &&
          (detail.block
            ? confirm("unblock_game", labels.unblock, labels.unblockTitle, labels.unblockBody, {}, false)
            : confirm("block_game", labels.block, labels.blockTitle, labels.blockBody))}
      </div>

      <Tabs
        label={labels.title}
        tabs={[
          {
            id: "unlocks",
            label: labels.unlocksTab,
            content: <UnlocksPanel detail={detail} target={target} canAct={canAct} labels={labels} reasonLabel={reasonLabel} reasonShared={reasonShared} action={action} />,
          },
          {
            id: "history",
            label: labels.historyTab,
            content: (
              <RemovalList
                removals={detail.removals}
                labels={labels}
                deletedAccount={deletedAccount}
                restore={(removal) => canAct && !removal.restoredAt && confirm("restore_unlock", labels.restore, labels.restoreTitle, labels.restoreBody, { removalId: removal.id }, false)}
              />
            ),
          },
        ]}
      />
    </div>
  );
}

function UnlocksPanel({
  detail,
  target,
  canAct,
  labels,
  reasonLabel,
  reasonShared,
  action,
}: {
  detail: ShownGameDetail;
  target: Record<string, string>;
  canAct: boolean;
  labels: Labels;
  reasonLabel: string;
  reasonShared: string;
  action: (formData: FormData) => void;
}) {
  const id = useId();
  if (detail.unlocks.length === 0) {
    return <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{labels.noUnlocks}</p>;
  }

  return (
    <form action={action} className="flex flex-col gap-6">
      <input type="hidden" name="op" value="remove_unlocks" />
      {Object.entries(target).map(([name, value]) => (
        <input key={name} type="hidden" name={name} value={value} />
      ))}
      <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
        {detail.unlocks.map((unlock) => (
          <li key={unlock.apiKeyName} className="flex items-start gap-3 p-4">
            {canAct && (
              <input
                type="checkbox"
                name="apiKeyNames"
                value={unlock.apiKeyName}
                aria-label={interpolate(labels.select, { title: unlock.title })}
                className="mt-1 size-4 shrink-0 accent-accent"
              />
            )}
            <AchievementIcon icon={unlock.icon} rarityTier={unlock.rarityTier} className="size-11 text-lg" />
            <div className="flex min-w-0 flex-col gap-1">
              <p className="flex flex-wrap items-center gap-2 font-semibold">
                <span className="wrap-anywhere">{unlock.title}</span>
                <Badge tone={unlock.hardcoreUnlockedAt ? "gold" : "neutral"}>{unlock.hardcoreUnlockedAt ? labels.hardcore : labels.softcore}</Badge>
              </p>
              <p className="font-mono text-xs text-subtle" translate="no">
                {unlock.apiKeyName}
              </p>
              <p className="text-xs text-muted">
                {interpolate(labels.earned, { date: unlock.earnedText })}
                {unlock.hardcoreText && ` · ${interpolate(labels.hardcoreAt, { date: unlock.hardcoreText })}`}
                {" · "}
                {unlock.sessionNumber ? interpolate(labels.sessionLabel, { number: String(unlock.sessionNumber) }) : labels.noSession}
              </p>
            </div>
          </li>
        ))}
      </ul>

      <section className="flex flex-col gap-3">
        <h3 className="font-display text-lg font-semibold">{labels.sessionsHeading}</h3>
        {detail.sessions.map((session) => (
          <SessionDetails key={session.id} session={session} labels={labels} />
        ))}
      </section>

      {canAct && (
        <fieldset className="flex flex-col gap-4 rounded-xl border border-border p-4">
          <legend className="px-1 font-display text-lg font-semibold">{labels.actionHeading}</legend>
          <Choice name="mode" legend={labels.mode} options={(["remove", "downgrade"] as const).map((mode) => [mode, labels.modes[mode], labels.modeHelp[mode]])} />
          <Choice name="scope" legend={labels.scope} options={(["selected", "session", "all"] as const).map((scope) => [scope, labels.scopes[scope], null])} />
          <div className="flex flex-col gap-2">
            <label htmlFor={`${id}-session`} className="text-sm font-semibold">
              {labels.sessionPick}
            </label>
            <select id={`${id}-session`} name="sessionId" className={inputClasses}>
              {detail.sessions.map((session) => (
                <option key={session.id} value={session.id}>
                  {`${interpolate(labels.sessionLabel, { number: String(session.number) })} · ${session.startedText}`}
                </option>
              ))}
            </select>
          </div>
          <label className="flex items-start gap-2 text-sm">
            <input type="checkbox" name="blockGame" className="mt-0.5 size-4 shrink-0 accent-accent" />
            {labels.blockGame}
          </label>
          <div className="flex flex-col gap-2">
            <label htmlFor={`${id}-reason`} className="text-sm font-semibold">
              {reasonLabel}
            </label>
            <textarea id={`${id}-reason`} name="reason" required maxLength={500} rows={3} className={cx(inputClasses, "resize-none")} />
            <p className="text-xs text-subtle">{reasonShared}</p>
          </div>
          <SubmitButton label={labels.submit} pendingLabel={labels.submit} variant="danger" className="sm:self-start" />
        </fieldset>
      )}
    </form>
  );
}

// A radio group whose first option starts selected.
function Choice({ name, legend, options }: { name: string; legend: string; options: (readonly [string, string, string | null])[] }) {
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="mb-1 text-sm font-semibold">{legend}</legend>
      {options.map(([value, label, help], index) => (
        <label key={value} className="flex items-start gap-2 text-sm">
          <input type="radio" name={name} value={value} defaultChecked={index === 0} className="mt-0.5 size-4 shrink-0 accent-accent" />
          <span className="flex flex-col">
            {label}
            {help && <span className="text-xs text-subtle">{help}</span>}
          </span>
        </label>
      ))}
    </fieldset>
  );
}

function SessionDetails({ session, labels }: { session: ShownSession; labels: Labels }) {
  const build = session.verifiedBuild
    ? interpolate(session.verifiedBuildRetired ? labels.verifiedRetired : labels.verified, { label: session.verifiedBuild })
    : labels.unverified;
  const enabledToggles = session.toggles.filter((toggle) => toggle.enabled).map((toggle) => toggle.key);

  return (
    <details className="group rounded-xl border border-border">
      <summary className="flex min-h-11 cursor-pointer flex-wrap items-center gap-2 px-4 py-2 font-semibold hover:bg-surface-raised">
        {interpolate(labels.sessionLabel, { number: String(session.number) })}
        <Badge tone={session.verifiedBuild && !session.verifiedBuildRetired ? "success" : "gold"}>{build}</Badge>
        <Badge>{session.offline ? labels.offline : labels.online}</Badge>
        <span className="text-sm font-normal text-muted">{session.startedText}</span>
      </summary>
      <dl className="grid gap-x-4 gap-y-1 px-4 pb-4 text-sm sm:grid-cols-[auto_minmax(0,1fr)]">
        <dt className="text-muted">{labels.platform}</dt>
        <dd translate="no">{`${session.platform} · ${session.arch}`}</dd>
        <dt className="text-muted">{labels.version}</dt>
        <dd className="wrap-anywhere" translate="no">
          {session.gameVersion}
        </dd>
        <dt className="text-muted">{labels.build}</dt>
        <dd className="font-mono text-xs break-all" translate="no">
          {session.buildHash}
        </dd>
        <dt className="text-muted">{labels.toggles}</dt>
        <dd className="wrap-anywhere" translate="no">
          {enabledToggles.length ? enabledToggles.join(", ") : labels.nothingListed}
        </dd>
        <dt className="text-muted">{labels.mods}</dt>
        <dd className="wrap-anywhere" translate="no">
          {session.mods.length ? session.mods.map((mod) => `${mod.id} ${mod.version}`).join(", ") : labels.nothingListed}
        </dd>
        {session.partyId && (
          <>
            <dt className="text-muted">{labels.party}</dt>
            <dd className="wrap-anywhere">{session.partyMembers.length ? interpolate(labels.partyWith, { players: session.partyMembers.join(", ") }) : labels.partyAlone}</dd>
          </>
        )}
        {session.softcoreReasons.length > 0 && (
          <>
            <dt className="text-muted">{labels.softcoreReasons}</dt>
            <dd>
              {session.softcoreReasons.map((reason) => labels.reasons[reason as keyof Labels["reasons"]] ?? reason).join(", ")}
              {session.downgradedText && ` · ${interpolate(labels.downgradedAt, { date: session.downgradedText })}`}
            </dd>
          </>
        )}
        <dt className="text-muted">{labels.started}</dt>
        <dd>{session.startedText}</dd>
        <dt className="text-muted">{labels.ended}</dt>
        <dd>{session.endedText ?? labels.stillOpen}</dd>
      </dl>
    </details>
  );
}

function RemovalList({
  removals,
  labels,
  deletedAccount,
  restore,
}: {
  removals: ShownRemoval[];
  labels: Labels;
  deletedAccount: string;
  restore: (removal: ShownRemoval) => ReactNode;
}) {
  if (removals.length === 0) {
    return <p className="rounded-xl border border-dashed border-border px-5 py-6 text-center text-sm text-muted">{labels.noRemovals}</p>;
  }

  return (
    <ul className="flex flex-col divide-y divide-border rounded-xl border border-border">
      {removals.map((removal) => (
        <li key={removal.id} className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex min-w-0 flex-col gap-1">
            <p className="flex flex-wrap items-center gap-2 font-semibold">
              <span className="wrap-anywhere">{removal.title}</span>
              <Badge tone={removal.kind === "remove" ? "gold" : "neutral"}>{removal.kind === "remove" ? labels.removed : labels.downgraded}</Badge>
            </p>
            <p className="text-xs text-muted">{interpolate(labels.original, { date: removal.originalText })}</p>
            <p className="text-sm wrap-anywhere">{removal.reason}</p>
            <p className="text-xs text-subtle">{interpolate(labels.by, { moderator: removal.moderatorUsername ?? deletedAccount, date: removal.removedText })}</p>
            {removal.restoredText && (
              <p className="text-xs text-success">{interpolate(labels.restored, { moderator: removal.restoredByUsername ?? deletedAccount, date: removal.restoredText })}</p>
            )}
          </div>
          {restore(removal)}
        </li>
      ))}
    </ul>
  );
}
