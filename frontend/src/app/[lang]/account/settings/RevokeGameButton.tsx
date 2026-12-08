"use client";

import { useId, useRef, useTransition } from "react";
import type { Locale } from "@/i18n/config";
import { interpolate } from "@/i18n/format";
import type { Messages } from "@/i18n/server";
import { revokeGameAction } from "./actions";

const dangerClasses =
  "inline-flex min-h-11 items-center justify-center gap-2 rounded-lg bg-danger px-5 py-2 text-center font-semibold text-on-accent transition-opacity hover:opacity-85 disabled:cursor-not-allowed disabled:opacity-60";

/** Disconnecting a game signs it out on that device. Like disconnecting a platform, it asks again in
 *  a dialog that opens with focus on Cancel.
**/
export function RevokeGameButton({
  id,
  game,
  device,
  locale,
  messages,
}: {
  id: string;
  game: string;
  device: string;
  locale: Locale;
  messages: Messages["auth"]["account"];
}) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  const [pending, startTransition] = useTransition();

  function confirm() {
    dialogRef.current?.close();
    const form = new FormData();
    form.set("id", id);
    form.set("locale", locale);
    startTransition(() => revokeGameAction(form));
  }

  return (
    <>
      <button type="button" disabled={pending} onClick={() => dialogRef.current?.showModal()} className={`${dangerClasses} w-full sm:w-auto`}>
        {pending ? messages.disconnecting : messages.disconnect}
      </button>
      <dialog
        ref={dialogRef}
        aria-labelledby={titleId}
        className="m-auto w-[calc(100vw-2rem)] max-w-md rounded-xl border border-border-strong bg-surface p-5 text-foreground backdrop:bg-background/75"
      >
        <h2 id={titleId} className="font-display text-xl font-semibold wrap-anywhere">
          {interpolate(messages.disconnectGameTitle, { game })}
        </h2>
        <p className="mt-3 text-sm leading-relaxed text-muted wrap-anywhere">{interpolate(messages.disconnectGameBody, { game, device })}</p>
        <div className="mt-5 flex flex-col gap-3 sm:flex-row-reverse">
          <button type="button" onClick={confirm} className={`${dangerClasses} flex-1`}>
            {messages.disconnectGameConfirm}
          </button>
          <button
            type="button"
            autoFocus
            onClick={() => dialogRef.current?.close()}
            className="inline-flex min-h-11 flex-1 items-center justify-center rounded-lg border border-border-strong bg-surface-raised px-5 font-semibold transition-colors hover:border-accent"
          >
            {messages.disconnectCancel}
          </button>
        </div>
      </dialog>
    </>
  );
}
