"use client";

import { adminAction, type AdminState } from "@/app/[lang]/admin/actions";
import { FormMessage } from "@/components/auth/FormParts";
import { usePanelForm } from "@/components/dev/DevParts";
import type { Messages } from "@/i18n/server";

export type AdminCopy = Messages["admin"];

const idle: AdminState = { status: "idle" };

export const useAdminForm = () => usePanelForm(adminAction, idle);

// The result line of an admin form; announced to screen readers when it changes.
export function AdminMessage({ state, copy }: { state: AdminState; copy: AdminCopy }) {
  return (
    <FormMessage
      tone={state.status === "done" ? "success" : "danger"}
      message={state.status === "error" ? copy.errors[state.error] : state.status === "done" ? copy.saved : null}
    />
  );
}
