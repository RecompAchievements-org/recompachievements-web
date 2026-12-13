"use client";

import { ConfirmButton } from "@/components/dev/DevParts";
import { VerifiedIcon } from "@/components/ui/VerifiedIcon";
import { interpolate } from "@/i18n/format";
import { cx } from "@/lib/cx";
import { AdminMessage, useAdminForm, type AdminCopy } from "./AdminParts";

/** Whether the game is in the home page's Ready to Play section, and the button that releases or
 *  withdraws it, each behind a confirmation. Only a game whose set is published and that has a
 *  verified build can be released; otherwise the panel says why instead of offering the button.
 *  The API checks it again.
**/
export function ReadyPanel({
  slug,
  readySince,
  published,
  hasVerifiedBuild,
  copy,
}: {
  slug: string;
  readySince: string | null;
  published: boolean;
  hasVerifiedBuild: boolean;
  copy: AdminCopy;
}) {
  const { state, pending, send } = useAdminForm();
  const text = copy.ready;
  const ready = readySince !== null;
  const canRelease = published && hasVerifiedBuild;

  return (
    <div className="flex flex-col gap-4">
      <AdminMessage state={state} copy={copy} />
      <div
        className={cx(
          "flex flex-col gap-4 rounded-xl border p-4 sm:flex-row sm:items-center sm:justify-between",
          ready ? "border-success/40 bg-success/5" : "border-border",
        )}
      >
        <div className="flex min-w-0 items-start gap-3">
          <VerifiedIcon muted={!ready} className="mt-0.5 size-6" />
          <div className="flex min-w-0 flex-col gap-1">
            <p className="font-semibold">{ready ? text.isReady : text.notReady}</p>
            <p className="text-sm text-muted">
              {ready
                ? interpolate(text.since, { date: readySince })
                : !published
                  ? text.needsPublished
                  : !hasVerifiedBuild
                    ? text.needsBuild
                    : text.canRelease}
            </p>
          </div>
        </div>
        {ready ? (
          <ConfirmButton
            label={text.withdraw}
            title={text.withdrawTitle}
            body={text.withdrawBody}
            confirmLabel={text.withdraw}
            cancelLabel={copy.cancel}
            fields={{ op: "withdraw_game", slug }}
            action={send}
            pending={pending}
            className="w-full shrink-0 sm:w-auto"
          />
        ) : (
          canRelease && (
            <ConfirmButton
              danger={false}
              label={text.release}
              title={text.releaseTitle}
              body={text.releaseBody}
              confirmLabel={text.release}
              cancelLabel={copy.cancel}
              fields={{ op: "release_game", slug }}
              action={send}
              pending={pending}
              className="w-full shrink-0 sm:w-auto"
            />
          )
        )}
      </div>
    </div>
  );
}
