"use client";

import Link from "next/link";
import { useActionState } from "react";
import { FormMessage, ResultCard, SubmitButton } from "@/components/auth/FormParts";
import { interpolate } from "@/i18n/format";
import { rich } from "@/i18n/rich";
import type { Messages } from "@/i18n/server";
import { decideLinkAction, type LinkDecisionState } from "./actions";

const idle: LinkDecisionState = { status: "idle" };

// The game and device asking to be linked, with Approve and Deny; the answer replaces the buttons.
export function LinkDecisionPanel({
  code,
  gameTitle,
  gameHref,
  deviceName,
  expires,
  username,
  settingsHref,
  messages,
}: {
  code: string;
  gameTitle: string;
  gameHref: string;
  deviceName: string;
  expires: string;
  username: string;
  settingsHref: string;
  messages: Messages["link"];
}) {
  const [state, formAction] = useActionState(decideLinkAction, idle);

  if (state.status === "approved") {
    return (
      <ResultCard tone="success" title={messages.approvedTitle}>
        <p className="text-muted">
          {rich(messages.approvedBody, {
            settings: (
              <Link href={settingsHref} className="text-accent underline hover:text-accent-strong">
                {messages.settingsLink}
              </Link>
            ),
          })}
        </p>
      </ResultCard>
    );
  }

  if (state.status === "denied") {
    return (
      <ResultCard tone="success" title={messages.deniedTitle}>
        <p className="text-muted">{messages.deniedBody}</p>
      </ResultCard>
    );
  }

  return (
    <form action={formAction} className="flex flex-col gap-5">
      <input type="hidden" name="code" value={code} />
      <h2 className="font-display text-xl font-semibold">{messages.confirmHeading}</h2>
      <dl className="grid grid-cols-[minmax(0,1fr)] gap-x-6 gap-y-3 sm:grid-cols-[auto_minmax(0,1fr)]">
        <dt className="text-sm text-muted">{messages.gameLabel}</dt>
        <dd className="-mt-2 font-semibold wrap-anywhere sm:mt-0">
          <Link href={gameHref} className="text-accent underline hover:text-accent-strong">
            {gameTitle}
          </Link>
        </dd>
        <dt className="text-sm text-muted">{messages.deviceLabel}</dt>
        <dd className="-mt-2 font-semibold wrap-anywhere sm:mt-0">{deviceName}</dd>
        <dt className="text-sm text-muted">{messages.codeLabel}</dt>
        <dd className="-mt-2 font-mono font-semibold sm:mt-0" translate="no">
          {code}
        </dd>
        <dt className="text-sm text-muted">{messages.expiresLabel}</dt>
        <dd className="-mt-2 font-semibold sm:mt-0">{expires}</dd>
      </dl>
      <p className="text-sm leading-relaxed text-muted">{interpolate(messages.confirmBody, { username })}</p>
      {state.status === "error" && <FormMessage message={messages.errors[state.error]} />}
      <div className="flex flex-col gap-3 sm:flex-row">
        <SubmitButton name="decision" value="approve" label={messages.approve} pendingLabel={messages.working} className="w-full sm:w-auto" />
        <SubmitButton
          name="decision"
          value="deny"
          variant="secondary"
          label={messages.deny}
          pendingLabel={messages.working}
          className="w-full sm:w-auto"
        />
      </div>
    </form>
  );
}
