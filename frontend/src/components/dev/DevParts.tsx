"use client";

import { startTransition, useActionState, useId, useRef, useState, type FormEvent, type ReactNode } from "react";
import { devAction, type DevState } from "@/app/[lang]/dev/actions";
import { FormMessage } from "@/components/auth/FormParts";
import type { Messages } from "@/i18n/server";
import { cx } from "@/lib/cx";

export type DevCopy = Messages["dev"];

export const idleState: DevState = { status: "idle" };

/** The state of a panel's forms, which share one result line: each form says what it does in its
 *  "op" field, and `pendingOp` names the one being sent. Forms submit through onSubmit inside a
 *  transition instead of `action`, so React doesn't reset them afterwards: a refused change keeps
 *  what the developer typed.
**/
export function useDevForm() {
  const [state, dispatch, pending] = useActionState(devAction, idleState);
  const [op, setOp] = useState<string | null>(null);
  function send(formData: FormData) {
    setOp(String(formData.get("op") ?? ""));
    dispatch(formData);
  }
  function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const formData = new FormData(event.currentTarget, (event.nativeEvent as SubmitEvent).submitter);
    startTransition(() => send(formData));
  }
  return { state, pending, pendingOp: pending ? op : null, send, onSubmit };
}

export function PendingButton({
  label,
  pendingLabel,
  pending,
  disabled = false,
  variant = "primary",
  className,
}: {
  label: string;
  pendingLabel: string;
  pending: boolean;
  disabled?: boolean;
  variant?: "primary" | "secondary";
  className?: string;
}) {
  return (
    <button type="submit" disabled={pending || disabled} className={cx(variant === "primary" ? primaryButton : secondaryButton, className)}>
      {pending && (
        <span
          aria-hidden="true"
          className={cx("size-4 shrink-0 animate-spin rounded-full border-2 border-t-transparent", variant === "primary" ? "border-on-accent" : "border-foreground")}
        />
      )}
      {pending ? pendingLabel : label}
    </button>
  );
}

// Whether the API flagged this field (or, with a trailing "[", any field inside it).
export function hasFieldError(state: DevState, field: string) {
  return state.status === "error" && state.fields.some((name) => name.toLowerCase() === field.toLowerCase() || name.toLowerCase().startsWith(`${field.toLowerCase()}.`));
}

// The result line of a portal form; announced to screen readers when it changes.
export function DevMessage({ state, copy }: { state: DevState; copy: DevCopy }) {
  return (
    <FormMessage
      tone={state.status === "done" ? "success" : "danger"}
      message={state.status === "error" ? copy.errors[state.error] : state.status === "done" ? copy.saved : null}
    />
  );
}

export function SectionHeading({ id, title, intro, children }: { id: string; title: string; intro: string; children?: ReactNode }) {
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 id={id} className="font-display text-xl font-semibold sm:text-2xl">
          {title}
        </h2>
        {children}
      </div>
      <p className="text-sm leading-relaxed text-muted">{intro}</p>
    </div>
  );
}

const baseButton =
  "inline-flex min-h-11 items-center justify-center gap-2 rounded-lg px-5 py-2 text-center font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-60";
export const secondaryButton = cx(baseButton, "border border-border-strong bg-surface-raised text-foreground hover:border-accent");
export const primaryButton = cx(baseButton, "bg-accent text-on-accent hover:bg-accent-strong disabled:hover:bg-accent");
const dangerOutlineButton = cx(baseButton, "border border-danger/50 bg-surface-raised text-danger hover:border-danger");
export const dangerButton = cx(baseButton, "bg-danger text-on-accent transition-opacity hover:opacity-85");

/** A button that asks for confirmation in a dialog (focus starts on Cancel), then sends `fields`
 *  through `action`. The dialog closes before the request, so the result line is never hidden.
**/
export function ConfirmButton({
  label,
  title,
  body,
  confirmLabel,
  cancelLabel,
  fields,
  action,
  pending,
  danger = true,
  className,
}: {
  label: string;
  title: string;
  body: string;
  confirmLabel: string;
  cancelLabel: string;
  fields: Record<string, string>;
  action: (formData: FormData) => void;
  pending: boolean;
  danger?: boolean;
  className?: string;
}) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const titleId = useId();

  function confirm() {
    dialogRef.current?.close();
    const form = new FormData();
    for (const [name, value] of Object.entries(fields)) form.set(name, value);
    startTransition(() => action(form));
  }

  return (
    <>
      <button type="button" disabled={pending} onClick={() => dialogRef.current?.showModal()} className={cx(danger ? dangerOutlineButton : secondaryButton, className)}>
        {label}
      </button>
      <dialog
        ref={dialogRef}
        aria-labelledby={titleId}
        className="m-auto w-[calc(100vw-2rem)] max-w-md rounded-xl border border-border-strong bg-surface p-5 text-foreground backdrop:bg-background/75"
      >
        <h2 id={titleId} className="font-display text-xl font-semibold">
          {title}
        </h2>
        <p className="mt-3 text-sm leading-relaxed text-muted">{body}</p>
        <div className="mt-5 flex flex-col gap-3 sm:flex-row-reverse">
          <button type="button" onClick={confirm} className={cx(danger ? dangerButton : primaryButton, "flex-1")}>
            {confirmLabel}
          </button>
          <button type="button" autoFocus onClick={() => dialogRef.current?.close()} className={cx(secondaryButton, "flex-1")}>
            {cancelLabel}
          </button>
        </div>
      </dialog>
    </>
  );
}
