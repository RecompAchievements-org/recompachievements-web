"use client";

import { setReviewAction, type SetReviewState } from "@/app/[lang]/moderation/sets/actions";
import { FormMessage } from "@/components/auth/FormParts";
import { ConfirmButton, usePanelForm } from "@/components/dev/DevParts";
import type { Messages } from "@/i18n/server";

export type SetReviewCopy = Messages["moderation"]["sets"];

const idle: SetReviewState = { status: "idle" };

/** Approve or return a draft. Each decision is confirmed in a dialog: a return needs a note for the
 *  developers, an approval may carry one for the record. Until a set is first published
 *  (`preview`), it can also be approved as a preview: shown on the site but collecting no unlocks,
 *  for recomps that haven't integrated the SDK yet. A preview set is published only when its
 *  developers requested publication and the game has a verified build; otherwise the panel says
 *  what's missing. The page keeps the panel mounted when no draft is waiting, so the result of a
 *  decision stays on screen after the page refreshes.
**/
export function SetReviewPanel({
  slug,
  waiting,
  canReview,
  preview,
  publicationRequested,
  hasVerifiedBuild,
  copy,
}: {
  slug: string;
  waiting: boolean;
  canReview: boolean;
  preview: boolean;
  publicationRequested: boolean;
  hasVerifiedBuild: boolean;
  copy: SetReviewCopy;
}) {
  const { state, pending, send } = usePanelForm(setReviewAction, idle);
  const publishBlocked = !preview ? null : !publicationRequested ? copy.publishNotRequested : !hasVerifiedBuild ? copy.publishNoBuild : null;

  return (
    <div className="flex flex-col gap-4">
      <FormMessage
        tone={state.status === "done" ? "success" : "danger"}
        message={state.status === "error" ? copy.errors[state.error] : state.status === "done" ? copy.decided : null}
      />
      {!waiting ? null : canReview ? (
        <div className="flex flex-col gap-3">
          {publishBlocked && <p className="rounded-lg border border-border px-4 py-3 text-sm text-muted">{publishBlocked}</p>}
          <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap">
            {preview && (
              <ConfirmButton
                label={copy.approvePreview}
                title={copy.approvePreviewTitle}
                body={copy.approvePreviewBody}
                confirmLabel={copy.approvePreview}
                cancelLabel={copy.cancel}
                reasonLabel={copy.approveNote}
                reasonOptional
                maxReason={1000}
                fields={{ op: "approve_preview", slug }}
                action={send}
                pending={pending}
                danger={false}
                className="w-full sm:w-auto"
              />
            )}
            {!publishBlocked && (
              <ConfirmButton
                label={preview ? copy.approvePublish : copy.approve}
                title={copy.approveTitle}
                body={copy.approveBody}
                confirmLabel={preview ? copy.approvePublish : copy.approve}
                cancelLabel={copy.cancel}
                reasonLabel={copy.approveNote}
                reasonOptional
                maxReason={1000}
                fields={{ op: "approve", slug }}
                action={send}
                pending={pending}
                danger={false}
                className="w-full sm:w-auto"
              />
            )}
            <ConfirmButton
              label={copy.return}
              title={copy.returnTitle}
              body={copy.returnBody}
              confirmLabel={copy.return}
              cancelLabel={copy.cancel}
              reasonLabel={copy.returnNote}
              maxReason={1000}
              fields={{ op: "return", slug }}
              action={send}
              pending={pending}
              className="w-full sm:w-auto"
            />
          </div>
        </div>
      ) : (
        state.status === "idle" && <p className="rounded-lg border border-border px-4 py-3 text-sm text-muted">{copy.cannotReview}</p>
      )}
    </div>
  );
}
